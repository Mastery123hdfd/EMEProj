using UnityEngine;

namespace Cty.World
{
    public static class UnitsStatics
    {
        private static Material allyMaterial;
        private static Material enemyMaterial;

        public static Material Ally
        {
            get
            {
                if (allyMaterial == null)
                    allyMaterial = Resources.Load<Material>("Materials/Ally");
                return allyMaterial;
            }
        }

        public static Material Enemy
        {
            get
            {
                if (enemyMaterial == null)
                    enemyMaterial = Resources.Load<Material>("Materials/Enemy");
                return enemyMaterial;
            }
        }

        public static Material GetSideMaterial(bool side)
        {
            return side ? Ally : Enemy;
        }

        public static void ApplySideMaterial(GameObject go, bool side)
        {
            if (go == null) return;
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            ApplySideMaterial(renderers, side);
        }

        public static void ApplySideMaterial(Renderer[] renderers, bool side)
        {
            if (renderers == null || renderers.Length == 0) return;
            Material mat = GetSideMaterial(side);
            if (mat == null) return;

            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                    renderers[i].sharedMaterial = mat;
            }
        }
    }
}