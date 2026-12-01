using UnityEngine;
using UnityEngine.UIElements;

namespace Cty.World
{
    public abstract class UnitSpawnerBase : MonoBehaviour
    {
        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private GameObject nPrefab;
        [SerializeField] private float spawnRadiusPixels = 5f;
        [SerializeField] private float coordinateUnitsPerPixel = 1f;

        private Button nButton;
        private County selectedCounty;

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
            if (nPrefab == null)
            {
                Debug.LogError($"{UnitName}Spawner: Assign the {UnitName} GameObject in the Inspector.", this);
                return;
            }

            if (selectedCounty == null)
            {
                Debug.LogWarning($"Select a county before spawning {UnitName}.", this);
                return;
            }

            Vector2 offset = Random.insideUnitCircle * spawnRadiusPixels * coordinateUnitsPerPixel;
            Vector2 spawnPosition = new Vector2(selectedCounty.x, selectedCounty.y) + offset;
            Vector3 position = UnitBody.ToWorldPosition(spawnPosition.x, spawnPosition.y);
            GameObject clone = Instantiate(nPrefab, position, nPrefab.transform.rotation);

            if (!TrySetCoordinates(clone, spawnPosition))
            {
                Debug.LogError($"The {UnitName} GameObject has no {UnitName} component.", this);
                Destroy(clone);
                return;
            }

            Units unit = FindUnitComponent(clone);
            if (unit == null)
            {
                Debug.LogError($"The {UnitName} GameObject component does not implement Units.", this);
                Destroy(clone);
                return;
            }

            Army army = ArmyHandler.EnsureCentral(selectedCounty);
            if (army == null || !army.AddUnit(unit))
            {
                Debug.LogWarning($"Could not add {UnitName} to the selected county's army. Check its capacity.", this);
                Destroy(clone);
                return;
            }

            unit.SetCoordinates(spawnPosition.x, spawnPosition.y);
            unit.GO = clone;
            UnitBody body = clone.GetComponent<UnitBody>();
            if (body == null) body = clone.AddComponent<UnitBody>();
            body.Bind(unit);
            clone.name = $"{UnitName} ({selectedCounty.name})";
            clone.SetActive(true);
            Debug.Log($"Spawned {UnitName} into army '{army.Name}' at {selectedCounty.name}.", this);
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
