using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace Cty.Handler
{
    /// <summary>
    /// Attach to the same GameObject as the UIDocument.
    /// Finds the Button named "SpeedModifier" inside the VisualElement named "armyActions".
    /// Each click cycles its text 1.0x -> 1.5x -> 2.0x -> 10.0x -> 1.0x ...
    /// and stores the matching number in WorldHandler.SpeedModifier.
    /// </summary>
    public class SpeedModifierButton : MonoBehaviour
    {
        public string containerName = "armyActions";
        public string buttonName = "SpeedModifier";

        static readonly float[] Speeds = { 1.0f, 1.5f, 2.0f, 10.0f };

        int index;
        Button button;

        void Start()
        {
            UIDocument doc = GetComponent<UIDocument>();
            if (doc == null)
            {
                Debug.LogError("SpeedModifierButton: no UIDocument on this GameObject.", this);
                return;
            }

            VisualElement root = doc.rootVisualElement;
            VisualElement container = root.Q<VisualElement>(containerName);
            if (container == null)
            {
                Debug.LogWarning($"SpeedModifierButton: no VisualElement named '{containerName}' found, searching the whole UI instead.", this);
                container = root;
            }

            // Look the button up by name first, then by its text.
            button = container.Q<Button>(buttonName);
            if (button == null)
                button = container.Query<Button>().Where(b => b.text == buttonName).First();

            if (button == null)
            {
                Debug.LogError($"SpeedModifierButton: no Button named or labeled '{buttonName}' found.", this);
                return;
            }

            index = 0;
            Apply();
            button.clicked += OnClick;
        }

        void OnDestroy()
        {
            if (button != null) button.clicked -= OnClick;
        }

        void OnClick()
        {
            index = (index + 1) % Speeds.Length;
            Apply();
        }

        void Apply()
        {
            float speed = Speeds[index];
            WorldHandler.SpeedModifier = speed;
            Debug.Log("Speed has been changed to " + speed);
            button.text = speed.ToString("F1", CultureInfo.InvariantCulture) + "x";
        }
    }
}
