using UnityEngine;
using UnityEngine.UIElements;

namespace Cty.World
{
    public abstract class UnitSpawnerBase : MonoBehaviour
    {
        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private GameObject nPrefab;
        [SerializeField] private float spawnRadiusPixels = 10f;
        [SerializeField] private float coordinateUnitsPerPixel = 1f;

        private Button nButton;
        private County selectedCounty;

        public GameObject TemplatePrefab => nPrefab;
        public string UnitTypeName => UnitName;

        protected abstract string UnitName { get; }

        protected abstract bool TrySetCoordinates(GameObject clone, Vector2 position);

        protected virtual void OnEnable()
        {
            if (uiDocument == null)
                uiDocument = GetComponent<UIDocument>();

            if (uiDocument == null)
            {
                Debug.LogError($"{UnitName}Spawner: UIDocument not found.", this);
                return;
            }

            nButton = uiDocument.rootVisualElement.Q<Button>(UnitName);

            if (nButton == null)
            {
                Debug.LogError($"{UnitName}Spawner: Button named '{UnitName}' not found.", this);
                return;
            }

            nButton.clicked += Spawn;
        }

        protected virtual void OnDisable()
        {
            if (nButton != null)
                nButton.clicked -= Spawn;
        }

        public void SetSelectedCounty(County county)
        {
            selectedCounty = county;
        }

        private void Spawn()
        {
            County targetCounty = selectedCounty != null ? selectedCounty : Player.selected;
            if (!Player.CanControl(targetCounty))
            {
                Debug.LogWarning($"Select one of your own counties before spawning {UnitName}.", this);
                return;
            }

            Vector2 offset = Random.insideUnitCircle * spawnRadiusPixels * coordinateUnitsPerPixel;
            Vector2 spawnPosition = new Vector2(targetCounty.x, targetCounty.y) + offset;
            SpawnAt(targetCounty, spawnPosition, true);
        }

        public void SpawnFromNetwork(County targetCounty, Vector2 spawnPosition)
        {
            SpawnAt(targetCounty, spawnPosition, false);
        }

        private bool SpawnAt(County targetCounty, Vector2 spawnPosition, bool sendToServer)
        {
            if (targetCounty == null || !targetCounty.CanAffordUnitCost())
            {
                Debug.LogWarning($"{UnitName} costs 300 grain and 200 population; the selected county cannot afford it.", this);
                return false;
            }

            if (nPrefab == null)
            {
                Debug.LogError($"{UnitName}Spawner: Assign the {UnitName} GameObject in the Inspector.", this);
                return false;
            }

            Vector3 position = UnitBody.ToWorldPosition(spawnPosition.x, spawnPosition.y);
            GameObject clone = Instantiate(nPrefab, position, nPrefab.transform.rotation);

            if (!TrySetCoordinates(clone, spawnPosition))
            {
                Debug.LogError($"The {UnitName} GameObject has no {UnitName} component.", this);
                Destroy(clone);
                return false;
            }

            Units unit = FindUnitComponent(clone);
            if (unit == null)
            {
                Debug.LogError($"The {UnitName} GameObject component does not implement Units.", this);
                Destroy(clone);
                return false;
            }

            Army army = ArmyHandler.EnsureCentral(targetCounty);
            if (army == null || !army.AddUnit(unit))
            {
                Debug.LogWarning($"Could not add {UnitName} to the selected county's army. Check its capacity.", this);
                Destroy(clone);
                return false;
            }

            if (!targetCounty.TryPayUnitCost())
            {
                army.RemoveUnit(unit);
                Destroy(clone);
                return false;
            }

            foreach (Collider unitCollider in clone.GetComponentsInChildren<Collider>(true))
                unitCollider.enabled = false;

            unit.Side = targetCounty.side;
            unit.SetCoordinates(spawnPosition.x, spawnPosition.y);
            unit.GO = clone;
            UnitsStatics.ApplySideMaterial(clone, targetCounty.side);
            UnitBody body = clone.GetComponent<UnitBody>();
            if (body == null) body = clone.AddComponent<UnitBody>();
            body.Bind(unit);
            clone.name = $"{UnitName} ({targetCounty.name})";
            clone.SetActive(true);
            Debug.Log($"Spawned {UnitName} into army '{army.Name}' (Side={targetCounty.side}) at {targetCounty.name}.", this);

            if (sendToServer)
            {
                MultiplayerClient.SendAction(new MultiplayerPacket
                {
                    type = "deploy unit",
                    unitType = UnitName,
                    spawnMode = "county army",
                    countyId = targetCounty.id,
                    x = spawnPosition.x,
                    y = spawnPosition.y
                });
            }

            return true;
        }

        private static Units FindUnitComponent(GameObject gameObject)
        {
            foreach (MonoBehaviour component in gameObject.GetComponents<MonoBehaviour>())
            {
                Units unit = component as Units;
                if (unit != null) return unit;
            }
            return null;
        }
    }
}
