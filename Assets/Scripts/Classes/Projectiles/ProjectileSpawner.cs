using System.Collections.Generic;
using UnityEngine;

namespace Cty.World
{
    /// <summary>
    /// Put ONE of these on a GameObject in the scene. Each entry maps a projectile name
    /// (e.g. "FireProjectile", "CrossbowProjectile") to the prefab or scene object to copy when a unit fires.
    /// If a name has no entry, a prefab with that name in a Resources folder is used instead.
    /// To add a projectile for a new unit type, add an entry here and use the same name in its ProjectileWeapon.
    /// </summary>
    public class ProjectileSpawner : MonoBehaviour
    {
        [System.Serializable]
        public class Entry
        {
            public string name;
            public GameObject template;
        }

        public List<Entry> templates = new List<Entry>();

        static ProjectileSpawner instance;
        static readonly HashSet<string> reported = new HashSet<string>();

        void Awake()
        {
            instance = this;
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        /// <summary>Spawns a copy of the named projectile and launches it. Returns false if no template exists.</summary>
        public static bool Launch(string projectileName, Units owner, Vector2 from, Vector2 direction,
                                  float speed, float damage, float maxDistance, float hitRadius)
        {
            GameObject template = FindTemplate(projectileName);
            if (template == null)
            {
                if (reported.Add(projectileName))
                    Debug.LogError($"ProjectileSpawner: no template for '{projectileName}'. Add an entry to the ProjectileSpawner in the scene, or put a prefab with that name in a Resources folder.");
                return false;
            }

            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            Vector3 position = new Vector3(from.x, from.y, template.transform.position.z);
            GameObject go = Instantiate(template, position, Quaternion.Euler(0f, 0f, angle));
            go.SetActive(true);   // a scene object used as a template may be switched off

            Projectile projectile = go.GetComponent<Projectile>();
            if (projectile == null) projectile = go.AddComponent<Projectile>();
            projectile.Launch(owner, direction, speed, damage, maxDistance, hitRadius);
            return true;
        }

        static GameObject FindTemplate(string projectileName)
        {
            if (instance != null)
            {
                foreach (Entry entry in instance.templates)
                {
                    if (entry.name == projectileName && entry.template != null) return entry.template;
                }
            }
            return Resources.Load<GameObject>(projectileName);
        }
    }
}
