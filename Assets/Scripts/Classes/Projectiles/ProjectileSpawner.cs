using System.Collections.Generic;
using UnityEngine;

namespace Cty.World
{
    /// <summary>
    /// Put ONE of these on a GameObject in the scene. Each entry maps a projectile name
    /// (e.g. "FireProjectile", "CrossbowProjectile") to the prefab or scene object to copy when a unit fires.
    /// Without an entry, an active scene object with that name is used, followed by a prefab in a Resources folder.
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
                    Debug.LogError($"ProjectileSpawner: no template for '{projectileName}'. Add an entry to the ProjectileSpawner, name an active scene object '{projectileName}', or put a prefab with that name in a Resources folder.");
                return false;
            }

            Vector3 position = UnitBody.ToWorldPosition(from.x, from.y);
            Vector3 direction3D = new Vector3(direction.x, 0f, direction.y);
            Quaternion rotation = template.transform.rotation;
            if (direction3D.sqrMagnitude > 0f)
                // Preserve the template's authored orientation while aligning its long axis with the shot.
                rotation = Quaternion.FromToRotation(template.transform.up, direction3D.normalized) * rotation;

            GameObject go = Instantiate(template, position, rotation);
            foreach (Collider projectileCollider in go.GetComponentsInChildren<Collider>(true))
                projectileCollider.enabled = false;
            go.SetActive(true);   // a scene object used as a template may be switched off

            Projectile projectile = go.GetComponent<Projectile>();
            if (projectile == null) projectile = go.AddComponent<Projectile>();
            projectile.Launch(owner, from, direction, speed, damage, maxDistance, hitRadius);
            return true;
        }

        /// <summary>
        /// Spawns a copy of the named projectile and throws it on an arc (see ArcProjectile): it flies over the ground to
        /// 'landing' at the given launch angle and gravity, and splashes there. Returns false if no template exists.
        /// </summary>
        public static bool LaunchArc(string projectileName, Units owner, Vector2 from, Vector2 landing,
                                     float launchSpeed, float launchAngleDegrees, float gravity,
                                     float damage, float splashRadius)
        {
            GameObject template = FindTemplate(projectileName);
            if (template == null)
            {
                if (reported.Add(projectileName))
                    Debug.LogError($"ProjectileSpawner: no template for '{projectileName}'. Add an entry to the ProjectileSpawner, name an active scene object '{projectileName}', or put a prefab with that name in a Resources folder.");
                return false;
            }

            Vector3 position = UnitBody.ToWorldPosition(from.x, from.y);
            GameObject go = Instantiate(template, position, Quaternion.identity);
            foreach (Collider projectileCollider in go.GetComponentsInChildren<Collider>(true))
                projectileCollider.enabled = false;
            go.SetActive(true);   // a scene object used as a template may be switched off

            // An arcing projectile must not also fly straight, so drop the flat-shot component if the template has one.
            Projectile flat = go.GetComponent<Projectile>();
            if (flat != null) Destroy(flat);

            ArcProjectile arc = go.GetComponent<ArcProjectile>();
            if (arc == null) arc = go.AddComponent<ArcProjectile>();
            arc.Launch(owner, from, landing, launchSpeed, launchAngleDegrees, gravity, damage, splashRadius);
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

            GameObject inScene = GameObject.Find(projectileName);
            if (inScene != null) return inScene;

            return Resources.Load<GameObject>(projectileName);
        }
    }
}
