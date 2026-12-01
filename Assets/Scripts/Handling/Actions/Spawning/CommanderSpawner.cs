using UnityEngine;
using UnityEngine.UIElements;

namespace Cty.World
{
    public class CommanderSpawner : MonoBehaviour
    {
        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private GameObject nPrefab;

        [SerializeField] private float spawnRadiusPixels = 30f;
        [SerializeField] private float coordinateUnitsPerPixel = 1f;

        private string N = "Commander";

        private Button nButton;

        private Vector2 selectedCountyPosition;
        private bool hasSelectedCounty;

        private void OnEnable()
        {
            if (uiDocument == null)
                uiDocument = GetComponent<UIDocument>();

            if (uiDocument == null)
            {
                Debug.LogError("NSpawner: UIDocument not found.");
                return;
            }

            nButton = uiDocument.rootVisualElement.Q<Button>(N);

            if (nButton == null)
            {
                Debug.LogError("NSpawner: Button named " + N + " not found.");
                return;
            }

            nButton.clicked += SpawnN;
        }

        private void OnDisable()
        {
            if (nButton != null)
                nButton.clicked -= SpawnN;
        }

        // Call this whenever a county is selected.
        public void SetSelectedCountyPosition(Vector2 position)
        {
            selectedCountyPosition = position;
            hasSelectedCounty = true;
        }

        private void SpawnN()
        {
            if (nPrefab == null)
            {
                Debug.LogError($"NSpawner: Assign the {N} GameObject in the Inspector.");
                return;
            }

            if (!hasSelectedCounty)
            {
                Debug.LogWarning($"Select a county before spawning {N}.");
                return;
            }

            // Pick a random point within the radius.
            Vector2 offset = Random.insideUnitCircle
                * spawnRadiusPixels
                * coordinateUnitsPerPixel;

            Vector2 spawnPosition = selectedCountyPosition + offset;

            // Clone the N GameObject.
            Vector3 position = new Vector3(
                spawnPosition.x,
                spawnPosition.y,
                nPrefab.transform.position.z
            );

            GameObject clone = Instantiate(
                nPrefab,
                position,
                nPrefab.transform.rotation
            );

            // Initialize the clone's coordinate data.
            Commander nData = clone.GetComponent<Commander>();

            if (nData == null)
            {
                Debug.LogError($"The {N} GameObject has no {N} component.");
                Destroy(clone);
                return;
            }

            nData.SetCoordinates(spawnPosition.x, spawnPosition.y);
        }
    }
}