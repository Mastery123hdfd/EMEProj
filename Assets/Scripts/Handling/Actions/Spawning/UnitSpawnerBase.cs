using UnityEngine;
using UnityEngine.UIElements;

namespace Cty.World
{
    public abstract class UnitSpawnerBase : MonoBehaviour
    {
        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private GameObject nPrefab;
        [SerializeField] private float spawnRadiusPixels = 30f;
        [SerializeField] private float coordinateUnitsPerPixel = 1f;

        private Button nButton;
        private Vector2 selectedCountyPosition;
        private bool hasSelectedCounty;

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

        public void SetSelectedCountyPosition(Vector2 position)
        {
            selectedCountyPosition = position;
            hasSelectedCounty = true;
        }

        private void Spawn()
        {
            if (nPrefab == null)
            {
                Debug.LogError($"{UnitName}Spawner: Assign the {UnitName} GameObject in the Inspector.", this);
                return;
            }

            if (!hasSelectedCounty)
            {
                Debug.LogWarning($"Select a county before spawning {UnitName}.", this);
                return;
            }

            Vector2 offset = Random.insideUnitCircle * spawnRadiusPixels * coordinateUnitsPerPixel;
            Vector2 spawnPosition = selectedCountyPosition + offset;
            Vector3 position = new Vector3(spawnPosition.x, spawnPosition.y, nPrefab.transform.position.z);
            GameObject clone = Instantiate(nPrefab, position, nPrefab.transform.rotation);

            if (!TrySetCoordinates(clone, spawnPosition))
            {
                Debug.LogError($"The {UnitName} GameObject has no {UnitName} component.", this);
                Destroy(clone);
            }
        }
    }
}
