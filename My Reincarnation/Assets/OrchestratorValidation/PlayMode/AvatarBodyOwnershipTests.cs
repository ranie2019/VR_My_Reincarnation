using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
public class AvatarBodyOwnershipTests {
 GameObject root;
 Transform NewChild(string name) {var t=new GameObject(name).transform;t.SetParent(root.transform,false);return t;}
 [UnityTest] public IEnumerator IKModeDoesNotOverwriteHandAndBodyPoses() {
  root=new GameObject("AvatarValidationFixture");root.SetActive(false);
  var type=Type.GetType("AvatarBody, Assembly-CSharp",true);var c=root.AddComponent(type);
  var camera=NewChild("Headset");camera.position=new Vector3(0,1.7f,0);
  type.GetField("cameraCabeca").SetValue(c,camera);type.GetField("avatarControladoPorIK").SetValue(c,true);
  var targets=new Transform[4];int i=0;
  foreach(var f in new[]{"corpoAvatar","cabecaAvatar","maoEsquerdaAvatar","maoDireitaAvatar"}) {var t=NewChild(f);t.position=new Vector3(i+1,2,3);t.rotation=Quaternion.Euler(10,20,30);targets[i++]=t;type.GetField(f).SetValue(c,t);}
  type.GetField("controleEsquerdo").SetValue(c,NewChild("Left"));type.GetField("controleDireito").SetValue(c,NewChild("Right"));
  var before=new Vector3[4];var rotations=new Quaternion[4];for(i=0;i<4;i++){before[i]=targets[i].position;rotations[i]=targets[i].rotation;}
  root.SetActive(true);yield return null;yield return null;
  for(i=0;i<4;i++){Assert.That(Vector3.Distance(before[i],targets[i].position),Is.LessThan(.0001f));Assert.That(Quaternion.Angle(rotations[i],targets[i].rotation),Is.LessThan(.001f));}
 }
 Component ik;
 Type ikType;
 Transform shoulder,upper,forearm,hand,control,body;
 void Set(string field,object value){ikType.GetField(field).SetValue(ik,value);}
 Transform Bone(string name,Transform parent,Vector3 position) {
  var t=NewChild(name);t.SetParent(parent,false);t.localPosition=position;return t;
 }
 void BuildArm(bool fullBody,bool left=false) {
  root=new GameObject("ArmIKFixture");root.SetActive(false);
  body=NewChild("Body");
  shoulder=Bone("Shoulder",body,Vector3.zero);
  upper=Bone("Upper",shoulder,new Vector3(.08f,0,0));
  forearm=Bone("Forearm",upper,new Vector3(.3f,0,0));
  hand=Bone("Hand",forearm,new Vector3(.25f,0,0));
  control=NewChild("Control");control.position=upper.position+new Vector3(.4f,-.1f,.1f);
  ikType=Type.GetType("AvatarVRIKController, Assembly-CSharp",true);ik=root.AddComponent(ikType);
  Set("cameraCabeca",NewChild("Headset"));Set("corpoAvatar",body);
  string side=left?"Esquerdo":"Direito";
  Set("ombro"+side+"Avatar",shoulder);Set("braco"+side+"Avatar",upper);Set("antebraco"+side+"Avatar",forearm);
  Set(left?"maoEsquerdaAvatar":"maoDireitaAvatar",hand);Set("controle"+side,control);
  Set("usarIKBracoCorpoInteiro",fullBody);Set("moverCorpo",false);Set("ajustarPosicaoCamera",false);
  Set("acompanharOmbros",false);Set("suavizarBracos",false);Set("pesoBraco",1f);Set("pesoAntebraco",1f);
  root.SetActive(true);
  // Exercise the same LateUpdate dispatch deterministically without unrelated scene frames.
  ((Behaviour)ik).enabled=false;
 }
 void Solve(){ikType.GetMethod("LateUpdate",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(ik,null);}
 void AssertHand(Vector3 position,Quaternion rotation) {
  Assert.That(Vector3.Distance(hand.position,position),Is.LessThan(.0001f));
  Assert.That(Quaternion.Angle(hand.rotation,rotation),Is.LessThan(.01f));
 }

 [TestCase(false)] [TestCase(true)] public void FullBodyHandTracksCalibratedControl(bool left) {
  BuildArm(true,left);Set("suavizarBracos",true);Set("suavizarMaos",true);Set("suavizacao",.01f);
  Vector3 offset=new Vector3(.02f,-.03f,.04f),rotationOffset=new Vector3(12,35,-20);
  Set(left?"offsetPosicaoMaoEsquerda":"offsetPosicaoMaoDireita",offset);
  Set(left?"offsetRotacaoMaoEsquerda":"offsetRotacaoMaoDireita",rotationOffset);
  root.transform.SetPositionAndRotation(new Vector3(3,1,-2),Quaternion.Euler(0,65,0));
  root.transform.localScale=Vector3.one*1.2f;
  for(int i=0;i<12;i++) {
   control.position=body.TransformPoint(new Vector3(.2f+i*.06f,Mathf.Sin(i)*.2f,.15f));
   control.rotation=Quaternion.Euler(i*17,i*29,-i*13);Solve();
   AssertHand(control.TransformPoint(offset),control.rotation*Quaternion.Euler(rotationOffset));
  }
 }

 [Test] public void LegacySolverKeepsLengthsAndDoesNotTeleportHandToUnreachableControl() {
  BuildArm(false);control.position=upper.position+Vector3.right*2f;Solve();
  Assert.That(Vector3.Distance(upper.position,forearm.position),Is.EqualTo(.3f).Within(.0001f));
  Assert.That(Vector3.Distance(forearm.position,hand.position),Is.EqualTo(.25f).Within(.0001f));
  Assert.That(Vector3.Distance(control.position,hand.position),Is.GreaterThan(1f));
  Vector3 elbow=forearm.position,tip=hand.position;
  Set("alongamentoMaximo",1.5f);Set("direcaoCotoveloLocal",Vector3.up);Set("pesoTorcaoAntebraco",0f);Solve();
  Assert.That(Vector3.Distance(elbow,forearm.position),Is.LessThan(.0001f));
  Assert.That(Vector3.Distance(tip,hand.position),Is.LessThan(.0001f));
 }

 [TestCase(1f,.4f)] [TestCase(1.1f,.4f)] [TestCase(1f,.825f)]
 [TestCase(1.1f,.825f)] [TestCase(1.5f,.825f)]
 public void ActualSegmentLengthsRespectConfiguredReach(float maximum,float distance) {
  BuildArm(true);Set("alongamentoMaximo",maximum);control.position=upper.position+Vector3.right*distance;
  for(int i=0;i<5;i++) {
   Solve();AssertHand(control.position,control.rotation);
   float expected=Mathf.Clamp(distance/.55f,1f,maximum);
   Assert.That(Vector3.Distance(upper.position,forearm.position),Is.EqualTo(.3f*expected).Within(.0001f));
   Assert.That(Vector3.Distance(forearm.position,hand.position),Is.EqualTo(.25f*expected).Within(.0001f));
   Assert.That(upper.localScale,Is.EqualTo(Vector3.one));Assert.That(forearm.localScale,Is.EqualTo(Vector3.one));
  }
 }

 [TestCase(false)] [TestCase(true)] public void FullBodyRespectsReachWhileTrackingWristRotation(bool left) {
  BuildArm(true,left);
  Set("limitarPosicaoMaoAoAlcance",true);
  Set("alongamentoMaximo",1.05f);
  Vector3 direction=new Vector3(.8f,-.2f,.3f).normalized;
  control.rotation=Quaternion.Euler(20,30,40);
  control.position=upper.position+direction*.4f;
  Solve();
  AssertHand(control.position,control.rotation);
  control.position=upper.position+direction*1.2f;
  Solve();
  AssertHand(upper.position+direction*(.55f*1.05f),control.rotation);
  Assert.That(Vector3.Distance(upper.position,forearm.position),Is.EqualTo(.3f*1.05f).Within(.0001f));
  Assert.That(Vector3.Distance(forearm.position,hand.position),Is.EqualTo(.25f*1.05f).Within(.0001f));
 }

 [TestCase(false)] [TestCase(true)] public void ElbowIsDeterministicAndStaysOnPoleSide(bool left) {
  BuildArm(true,left);Solve();Vector3 previous=forearm.position;
  for(int i=0;i<20;i++){Solve();Assert.That(Vector3.Distance(previous,forearm.position),Is.LessThan(.0001f));}
  Vector3 pole=new Vector3(left?-.35f:.35f,-1f,-.4f);
  for(int i=0;i<=100;i++) {
   control.position=upper.position+new Vector3(.35f,-.1f,.1f+i*.001f);Solve();
   Vector3 direction=(control.position-upper.position).normalized;
   Assert.That(Vector3.Dot(Vector3.ProjectOnPlane(forearm.position-upper.position,direction),
    Vector3.ProjectOnPlane(pole,direction)),Is.GreaterThan(0f));
   if(i>0) Assert.That(Vector3.Distance(previous,forearm.position),Is.LessThan(.01f));
   previous=forearm.position;
  }
 }

 [TestCase(45f,90f,15f,36f)] [TestCase(5f,10f,5f,10f)]
 public void ControlTwistIsDistributedAndLimited(float upperLimit,float forearmLimit,float expectedUpper,float expectedForearm) {
  BuildArm(true);Set("pesoTorcaoBraco",0f);Set("pesoTorcaoAntebraco",0f);Solve();
  Quaternion restHand=forearm.rotation; // Synthetic chain has identity local hand rotation.
  Quaternion restUpper=upper.rotation,restForearm=forearm.rotation;
  Vector3 elbow=forearm.position,axis=(hand.position-elbow).normalized;
  control.rotation=Quaternion.AngleAxis(60f,axis)*restHand;
  Set("pesoTorcaoBraco",.25f);Set("pesoTorcaoAntebraco",.6f);
  Set("limiteTorcaoBracoGraus",upperLimit);Set("limiteTorcaoAntebracoGraus",forearmLimit);Solve();
  Assert.That(Quaternion.Angle(restUpper,upper.rotation),Is.EqualTo(expectedUpper).Within(.05f));
  Assert.That(Quaternion.Angle(restForearm,forearm.rotation),Is.EqualTo(expectedForearm).Within(.05f));
  Assert.That(Vector3.Distance(elbow,forearm.position),Is.LessThan(.0001f));AssertHand(control.position,control.rotation);
 }

 [UnityTest] public IEnumerator ShoulderFollowsSmoothlyWithinAngularLimit() {
  BuildArm(true);Set("acompanharOmbros",true);Set("pesoOmbro",1f);Set("velocidadeOmbro",4f);
  Set("limiteOmbroAlcanceGraus",25f);control.position=upper.position+new Vector3(.4f,.4f,0);
  Quaternion previous=shoulder.localRotation;
  for(int i=0;i<12;i++) {
   yield return null;Solve();
   Assert.That(Quaternion.Angle(Quaternion.identity,shoulder.localRotation),Is.LessThanOrEqualTo(25.01f));
   float step=25f*(1f-Mathf.Exp(-4f*Time.deltaTime));
   Assert.That(Quaternion.Angle(previous,shoulder.localRotation),Is.LessThanOrEqualTo(step+.05f));
   previous=shoulder.localRotation;AssertHand(control.position,control.rotation);
  }
  Assert.That(Quaternion.Angle(Quaternion.identity,shoulder.localRotation),Is.GreaterThan(0f));
 }
 [UnityTearDown] public IEnumerator Cleanup(){if(root)UnityEngine.Object.Destroy(root);yield return null;}
}
