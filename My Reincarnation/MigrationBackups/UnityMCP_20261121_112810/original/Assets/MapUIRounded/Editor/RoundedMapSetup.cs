using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace MyReincarnation.UI.Editor
{
    public static class RoundedMapSetup
    {
        private const string MaterialPath = "Assets/MapUIRounded/RoundedMapUI.mat";
        [MenuItem("My Reincarnation/Mapa/Aplicar cantos arredondados ao Image selecionado")]
        private static void Apply()
        {
            GameObject selected = Selection.activeGameObject;
            Image image = selected != null ? selected.GetComponent<Image>() : null;
            string[] names = { "Image", "Panel Map", "Button Map", "Image Menu", "Canvas Menu" };
            Transform current = selected != null ? selected.transform : null;
            bool correctPath = true;
            foreach (string expected in names)
            {
                if (current == null || current.name != expected) { correctPath = false; break; }
                current = current.parent;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode || image == null || !correctPath ||
                EditorUtility.IsPersistent(selected) || image.sprite == null)
            {
                Debug.LogError("Selecione, fora do Play Mode, o Image com Source Image = mapa em Canvas Menu/Image Menu/Button Map/Panel Map/Image, na Hierarchy. Nenhuma alteracao aplicada.");
                return;
            }
            Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null || material.shader == null || material.shader.name != RoundedMapImage.ShaderName ||
                ShaderUtil.ShaderHasError(material.shader))
            {
                Debug.LogError("Material RoundedMapUI ausente ou shader com erro. Aguarde a importacao e verifique o Console.");
                return;
            }
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Arredondar somente o Image do mapa");
            Undo.RecordObject(image, "Configurar material do mapa");
            image.material = material;
            image.type = Image.Type.Simple;
            image.preserveAspect = true;
            image.useSpriteMesh = false;
            if (selected.GetComponent<RoundedMapImage>() == null)
                Undo.AddComponent<RoundedMapImage>(selected);
            image.SetAllDirty();
            PrefabUtility.RecordPrefabInstancePropertyModifications(image);
            EditorSceneManager.MarkSceneDirty(selected.scene);
            Undo.CollapseUndoOperations(group);
            Debug.Log("Mapa configurado. Source Image preservado. Ajuste Corner Radius em RoundedMapUI.mat. Cena nao salva automaticamente; Ctrl+Z desfaz a aplicacao.", selected);
        }
    }
}
