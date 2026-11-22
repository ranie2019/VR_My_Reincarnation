using UnityEngine;
using UnityEngine.UI;

namespace MyReincarnation.UI
{
    // Arredonda os 4 cantos de qualquer Graphic (Image, RawImage) via shader. So visual: nao altera sprite, transform nem input.
    [DisallowMultipleComponent, RequireComponent(typeof(Graphic))]
    public sealed class RoundedMapGraphic : BaseMeshEffect, IMaterialModifier
    {
        public const string ShaderName = "My Reincarnation/UI/Rounded Map";
        private static readonly int HalfSizeId = Shader.PropertyToID("_RoundedHalfSize");
        private Material instance;
        private Vector2 halfSize = Vector2.one;

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive() || mesh.currentVertCount == 0) return;
            UIVertex vertex = default;
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i < mesh.currentVertCount; i++)
            {
                mesh.PopulateUIVertex(ref vertex, i);
                min = Vector2.Min(min, vertex.position);
                max = Vector2.Max(max, vertex.position);
            }
            Vector2 center = (min + max) * 0.5f;
            halfSize = (max - min) * 0.5f;
            for (int i = 0; i < mesh.currentVertCount; i++)
            {
                mesh.PopulateUIVertex(ref vertex, i);
                // uv0.xy continua sendo a UV original; zw leva so a posicao relativa ao centro.
                vertex.uv0.z = vertex.position.x - center.x;
                vertex.uv0.w = vertex.position.y - center.y;
                mesh.SetUIVertex(vertex, i);
            }
            if (instance != null) instance.SetVector(HalfSizeId, new Vector4(halfSize.x, halfSize.y, 0, 0));
        }

        public Material GetModifiedMaterial(Material baseMaterial)
        {
            if (!IsActive() || baseMaterial == null || baseMaterial.shader == null || baseMaterial.shader.name != ShaderName)
                return baseMaterial;
            if (instance == null)
                instance = new Material(baseMaterial) { name = "Rounded Map (instance)", hideFlags = HideFlags.HideAndDontSave };
            // Mantem o stencil/mascara recebidos e nunca altera um material compartilhado.
            instance.CopyPropertiesFromMaterial(baseMaterial);
            Material origem = graphic != null ? graphic.material : null;
            if (origem != null && origem.shader != null && origem.shader.name == ShaderName)
            {
                instance.SetFloat("_CornerRadius", origem.GetFloat("_CornerRadius"));
                instance.SetColor("_Color", origem.GetColor("_Color"));
            }
            instance.SetVector(HalfSizeId, new Vector4(halfSize.x, halfSize.y, 0, 0));
            return instance;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (graphic != null) graphic.SetMaterialDirty();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (graphic != null) graphic.SetMaterialDirty();
            if (instance == null) return;
            if (Application.isPlaying) Destroy(instance);
            else DestroyImmediate(instance);
            instance = null;
        }
    }
}
