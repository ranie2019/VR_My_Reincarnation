using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEditor;
public class AvatarPrefabValidationTests {
 const string Path = "Assets/Avatar/Player Corpo Inteiro.prefab";
 [Test] public void FullBodyPrefabKeepsIntegrationReferences() {
  var p=AssetDatabase.LoadAssetAtPath<GameObject>(Path); Assert.That(p,Is.Not.Null);
  var type=Type.GetType("AvatarBody, Assembly-CSharp",true);
  var body=p.GetComponentInChildren(type,true); Assert.That(body,Is.Not.Null);
  Assert.That((bool)type.GetField("avatarControladoPorIK").GetValue(body),Is.True);
  foreach(var f in new[]{"cameraCabeca","controleEsquerdo","controleDireito"})
   Assert.That(type.GetField(f).GetValue(body) as UnityEngine.Object,Is.Not.Null,f);
 }
 [Test] public void FullBodyPrefabHasUniformPositiveRootScale() {
  var p=AssetDatabase.LoadAssetAtPath<GameObject>(Path); Assert.That(p,Is.Not.Null);
  var s=p.transform.localScale; Assert.That(s.x,Is.GreaterThan(0));Assert.That(s.y,Is.EqualTo(s.x).Within(.0001f));Assert.That(s.z,Is.EqualTo(s.x).Within(.0001f));
 }
 [Test] public void FullBodyPrefabDoesNotRunTwoArmSolvers() {
  var p=AssetDatabase.LoadAssetAtPath<GameObject>(Path);var type=Type.GetType("AvatarVRIKController, Assembly-CSharp",true);
  var controllers=p.GetComponentsInChildren(type,true);Assert.That(controllers.Length,Is.EqualTo(1));
  var controller=(Behaviour)controllers[0];var analytic=controller.enabled&&(bool)type.GetField("moverBracos").GetValue(controller);
  Assert.That(analytic,Is.True);
  Assert.That((bool)type.GetField("usarIKBracoCorpoInteiro").GetValue(controller),Is.True);
  foreach(var component in p.GetComponentsInChildren<Component>(true).Where(c=>c && c.GetType().Name=="RigBuilder"))
   Assert.That(((Behaviour)component).enabled,Is.False,"RigBuilder compete com o IK analitico neste avatar");
 }

 [Test] public void NewArmModeIsExclusiveToFullBodyPrefab() {
  var type=Type.GetType("AvatarVRIKController, Assembly-CSharp",true);
  var normal=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Avatar/Player Teste.prefab");
  var online=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Avatar/Player Oline.prefab");
  Assert.That(normal,Is.Not.Null);Assert.That(online,Is.Not.Null);
  Assert.That(normal.GetComponentsInChildren(type,true),Is.Empty);
  var controllers=online.GetComponentsInChildren(type,true);Assert.That(controllers,Is.Not.Empty);
  foreach(var c in controllers) Assert.That((bool)type.GetField("usarIKBracoCorpoInteiro").GetValue(c),Is.False);
  var fixture=new GameObject("DefaultIKMode");
  try { Assert.That((bool)type.GetField("usarIKBracoCorpoInteiro").GetValue(fixture.AddComponent(type)),Is.False); }
  finally { UnityEngine.Object.DestroyImmediate(fixture); }
 }

 [Test] public void FullBodyArmSettingsAndBoneHierarchyAreValid() {
  var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Path);
  var type=Type.GetType("AvatarVRIKController, Assembly-CSharp",true);
  var c=prefab.GetComponentInChildren(type,true);
  foreach(var field in new[]{"pesoTorcaoAntebraco","pesoTorcaoBraco","inicioAcompanhamentoOmbro"})
   Assert.That((float)type.GetField(field).GetValue(c),Is.InRange(0f,1f),field);
  Assert.That((float)type.GetField("alongamentoMaximo").GetValue(c),Is.InRange(1f,1.5f));
  foreach(var field in new[]{"limiteTorcaoAntebracoGraus","limiteTorcaoBracoGraus","limiteOmbroAlcanceGraus","velocidadeOmbro"})
   Assert.That((float)type.GetField(field).GetValue(c),Is.GreaterThan(0f),field);
  Assert.That(((Vector3)type.GetField("direcaoCotoveloLocal").GetValue(c)).sqrMagnitude,Is.GreaterThan(.001f));
 }

 [Test] public void FullBodyBindsImportedRigAndEquipmentAnchors() {
  var scene=UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
  try {
   var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Path);
   Assert.That(prefab,Is.Not.Null);
   var player=(GameObject)PrefabUtility.InstantiatePrefab(prefab,scene);
   var type=Type.GetType("AvatarVRIKController, Assembly-CSharp",true);
   var bodyType=Type.GetType("AvatarBody, Assembly-CSharp",true);
   var ik=player.GetComponentInChildren(type,true);
   var avatar=player.GetComponent(bodyType);
   Assert.That(ik,Is.Not.Null);
   Assert.That(avatar,Is.Not.Null);
   const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
   type.GetMethod("ConfigurarRigCorpoInteiro",flags).Invoke(ik,null);
   type.GetMethod("ConfigurarBracosAutomaticamente",flags).Invoke(ik,null);
   foreach(var side in new[]{"Esquerda","Direita"}) {
    string ladoOsso=side=="Esquerda"?"Esquerdo":"Direito";
    var hand=(Transform)type.GetField("mao"+side+"Avatar").GetValue(ik);
    var forearm=(Transform)type.GetField("antebraco"+ladoOsso+"Avatar").GetValue(ik);
    var upper=(Transform)type.GetField("braco"+ladoOsso+"Avatar").GetValue(ik);
    var shoulder=(Transform)type.GetField("ombro"+ladoOsso+"Avatar").GetValue(ik);
    Assert.That(hand,Is.Not.Null,side);
    Assert.That(hand.parent,Is.SameAs(forearm));
    Assert.That(forearm.parent,Is.SameAs(upper));
    Assert.That(upper.parent,Is.SameAs(shoulder));
    Assert.That(bodyType.GetField("mao"+side+"Avatar").GetValue(avatar),Is.SameAs(hand));
   }
   Assert.That(bodyType.GetField("cabecaAvatar").GetValue(avatar),Is.Not.Null);
   Assert.That(bodyType.GetField("corpoAvatar").GetValue(avatar),Is.Not.Null);
  } finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
 }
}
