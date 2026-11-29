
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Cty.Fill
{
    public class SelfPaintFill : MonoBehaviour
    {
        [Header("Textures")]
        [SerializeField] private Texture2D map;
        [SerializeField] private Texture2D output;

        [Header("Painting")]
        [SerializeField] private Color color = Color.red;

        private Color32[] mapPixels;
        private bool createdOutput;

        private readonly List<int> selectedIndices = new List<int>();
        private readonly List<Color32> selectedOriginals = new List<Color32>();

        private Color32[] outputPixels;
        private bool initialized;

        private void Start()
        {
            Initialize();
        }

        private bool Initialize()
        {
            if (initialized)
                return true;

            if (map == null)
            {
                Debug.LogError(
                    "SelfPaintFill: Assign the region map texture.", this);
                enabled = false;
                return false;
            }

            if (!map.isReadable)
            {
                Debug.LogError(
                    "SelfPaintFill: Enable Read/Write in the map texture import settings.",
                    this);
                enabled = false;
                return false;
            }

            mapPixels = map.GetPixels32();

            if (output == null)
            {
                output = new Texture2D(
                    map.width,
                    map.height,
                    TextureFormat.RGBA32,
                    false);

                createdOutput = true;
            }

            if (output.width != map.width ||
                output.height != map.height)
            {
                Debug.LogError(
                    "SelfPaintFill: Output and map must have identical dimensions.",
                    this);

                enabled = false;
                return false;
            }

            output.filterMode = FilterMode.Point;
            output.wrapMode = TextureWrapMode.Clamp;

            // Clear the overlay at startup.
            outputPixels = new Color32[output.width * output.height];
            output.SetPixels32(outputPixels);
            output.Apply();

            AssignOutputToOverlay();

            initialized = true;
            return true;
        }

        private void AssignOutputToOverlay()
        {
            Renderer rend = GetComponent<Renderer>();

            if (rend != null)
            {
                // Use a material instance so other objects' materials
                // are not unintentionally modified.
                rend.material.mainTexture = output;
            }

            RawImage raw = GetComponent<RawImage>();

            if (raw != null)
                raw.texture = output;
        }

        private void OnDestroy()
        {
            if (createdOutput && output != null)
                Destroy(output);
        }

        // Preferred API: pass actual texture pixel coordinates.
        public void ColorAtPixel(int x, int y)
        {
            ColorAtPixel(x, y, color);
        }

        public void ColorAtPixel(int x, int y, Color paintColor)
        {
            if (!initialized && !Initialize())
                return;

            int w = map.width;
            int h = map.height;

            // Do not change the current selection for invalid clicks.
            if (x < 0 || x >= w || y < 0 || y >= h)
                return;

            int startIndex = y * w + x;
            Color32 target = mapPixels[startIndex];
            Color32 paint = paintColor;

            // Restore the previous highlighted region first.
            RestoreSelection(outputPixels);

            // If the pixel already has the requested color in the
            // source map, no visible overlay is needed.
            bool[] visited = new bool[mapPixels.Length];
            Queue<int> queue = new Queue<int>();

            TryEnqueue(startIndex, target, visited, queue);

            while (queue.Count > 0)
            {
                int index = queue.Dequeue();

                selectedIndices.Add(index);
                selectedOriginals.Add(outputPixels[index]);

                outputPixels[index] = paint;

                int px = index % w;
                int py = index / w;

                if (px > 0)
                    TryEnqueue(index - 1, target, visited, queue);

                if (px < w - 1)
                    TryEnqueue(index + 1, target, visited, queue);

                if (py > 0)
                    TryEnqueue(index - w, target, visited, queue);

                if (py < h - 1)
                    TryEnqueue(index + w, target, visited, queue);
            }

            output.SetPixels32(outputPixels);
            output.Apply(false, false);

            Debug.Log(
                $"Painted region containing {selectedIndices.Count} pixels.");
        }

        // Compatibility method for existing callers.
        // IMPORTANT: point must contain pixel coordinates, NOT world coordinates.
        public void ColorAtPoint(Vector3 point)
        {
            ColorAtPixel(
                Mathf.FloorToInt(point.x),
                Mathf.FloorToInt(point.z));
        }

        public void ClearSelection()
        {
            if (!initialized || selectedIndices.Count == 0)
                return;

            RestoreSelection(outputPixels);

            output.SetPixels32(outputPixels);
            output.Apply(false, false);
        }

        private void TryEnqueue(
            int index,
            Color32 target,
            bool[] visited,
            Queue<int> queue)
        {
            if (visited[index])
                return;

            if (!SameColor(mapPixels[index], target))
                return;

            visited[index] = true;
            queue.Enqueue(index);
        }

        private void RestoreSelection(Color32[] pixels)
        {
            for (int i = 0; i < selectedIndices.Count; i++)
            {
                pixels[selectedIndices[i]] = selectedOriginals[i];
            }

            selectedIndices.Clear();
            selectedOriginals.Clear();
        }

        private static bool SameColor(Color32 a, Color32 b)
        {
            return a.r == b.r &&
                   a.g == b.g &&
                   a.b == b.b &&
                   a.a == b.a;
        }
    }
}
