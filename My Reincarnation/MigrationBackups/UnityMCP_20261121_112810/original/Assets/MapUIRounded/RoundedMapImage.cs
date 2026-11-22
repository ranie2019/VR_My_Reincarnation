using UnityEngine;
using UnityEngine.UI;

namespace MyReincarnation.UI
{
    // Visual mesh/material adapter only. Does not change the sprite, transform or input.
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(Image))]
    [AddComponentMenu("My Reincarnation/UI/Rounded Map Image")]
    public sealed class RoundedMapImage : BaseMeshEffect, IMaterialModifier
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
                // xy remains the original sprite/atlas UV. No additional Canvas channels.
                vertex.uv0.z = vertex.position.x - center.x;
                vertex.uv0.w = vertex.position.y - center.y;
                mesh.SetUIVertex(vertex, i);
            }
            if (instance != null) instance.SetVector(HalfSizeId, new Vector4(halfSize.x, halfSize.y, 0, 0));
        }

        public Material GetModifiedMaterial(Material baseMaterial)
        {
            if (!IsActive() || baseMaterial == null || baseMaterial.shader.name != ShaderName)
                return baseMaterial;
            if (instance == null)
            {
                instance = new Material(baseMaterial) { name = "Rounded Map (instance)", hideFlags = HideFlags.HideAndDontSave };
            }
            // Copy the incoming stencil state as well: never mutate a shared Mask material.
            instance.CopyPropertiesFromMaterial(baseMaterial);
            // StencilMaterial caches its clone; take editable visual values from the asset.
            if (graphic.material != null && graphic.material.shader.name == ShaderName)
            {
                instance.SetFloat("_CornerRadius", graphic.material.GetFloat("_CornerRadius"));
                instance.SetColor("_Color", graphic.material.GetColor("_Color"));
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

#if UNITY_EDITOR
        // Refresh material Inspector edits, including when the Image is under a Mask.
        private void Update()
        {
            if (!Application.isPlaying && graphic != null) graphic.SetMaterialDirty();
        }
#endif
    }
}
