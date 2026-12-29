using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace F_EasyUIMask.Samples
{
    // The guide lives on the Canvas. Closing its overlay leaves the controls active.
    public sealed class GuideMaskExample : MonoBehaviour, IPointerClickHandler
    {
        [SerializeField] private FEasyUIMask mask;
        [SerializeField] private Image launch, ring, progress, tiles;
        [SerializeField] private RectTransform decoration;
        [SerializeField] private Image inputGuard;
        [SerializeField] private Text heading, description, counter, feedback, fadeLabel, toggleLabel;
        [SerializeField] private Button previous, next, fade, toggle;

        private static readonly string[] Titles =
        {
            "Find the ring", "Switch to the button", "Open three windows",
            "Include the badge", "Clip the pattern", "Soften the edges", "Cover the shapes"
        };

        private static readonly string[] Tips =
        {
            "Click the bright ring, then its center. Watch which object receives each click.",
            "One target changed. The sliced button keeps its rounded corners.",
            "The button, ring and filled sector share one overlay. Only the filled 37% is open.",
            "The button includes its children. The small dot is excluded from this step.",
            "The tiled row stops at a rectangular viewport and a hidden rounded mask.",
            "Margin changes the hit area. The outline and feather only affect the drawing.",
            "Now the shapes block clicks. Fade the overlay and try the same point again."
        };

        private int step;
        private bool faded;
        private bool closed;

        private void Start()
        {
            previous.onClick.AddListener(() => ShowStep((step + Titles.Length - 1) % Titles.Length));
            next.onClick.AddListener(() => ShowStep((step + 1) % Titles.Length));
            fade.onClick.AddListener(ToggleFade);
            toggle.onClick.AddListener(ToggleOverlay);
            // The scene has Target UI, Invert Mask and the package defaults set.
            // No explicit request is needed for the initial shape.
            StartCoroutine(Present(false));
        }

        public void ShowStep(int index)
        {
            step = Mathf.Clamp(index, 0, Titles.Length - 1);
            closed = faded = false;
            mask.CrossFadeAlpha(1, 0, true);
            mask.targetUI = step == 0 ? ring.rectTransform : launch.rectTransform;
            mask.useTargetList = step >= 2;
            mask.targets.Clear();
            if (mask.useTargetList)
            {
                var button = new MaskSource(launch.rectTransform, includeChildren: step >= 3);
                if (button.includeChildren) button.exclusions.Add(decoration);
                mask.targets.Add(button);
                mask.targets.Add(new MaskSource(ring.rectTransform));
                mask.targets.Add(new MaskSource(progress.rectTransform));
                if (step >= 4) mask.targets.Add(new MaskSource(tiles.rectTransform, applyClipping: true));
            }

            mask.invertMask = step != 6;
            mask.margin = step >= 5 ? 5 : 0;
            mask.strokeWidth = step >= 5 ? 3 : 0;
            mask.strokeColor = new Color32(112, 236, 211, 255);
            mask.feather = step >= 5 ? 12 : 0;
            StopAllCoroutines();
            StartCoroutine(Present(true));
        }

        private IEnumerator Present(bool refresh)
        {
            heading.text = Titles[step];
            description.text = Tips[step];
            counter.text = (step + 1).ToString("00") + "  /  " + Titles.Length.ToString("00");
            feedback.text = "Preparing...";
            fadeLabel.text = "Fade out";
            toggleLabel.text = "Close";
            fade.interactable = false;
            // This separate, transparent Image blocks clicks only on the demo board
            // while the mask is preparing. Navigation is always available.
            inputGuard.raycastTarget = true;
            if (refresh)
            {
                yield return null; // In a scrolling UI, wait for scrolling to settle here.
                Canvas.ForceUpdateCanvases();
                mask.RefreshMask();
            }

            uint requested = mask.RequestedRevision;
            while (mask.IsPreparing && mask.RequestedRevision == requested) yield return null;
            if (!mask.IsReady || mask.CommittedRevision != requested || mask.RequestedRevision != requested)
            {
                feedback.text = mask.FailureReason ?? "Request interrupted";
                yield break;
            }
            inputGuard.raycastTarget = false;
            fade.interactable = true;
            feedback.text = "Click anywhere on the board";
        }

        private void ToggleFade()
        {
            faded = !faded;
            mask.CrossFadeAlpha(faded ? 0 : 1, 0.35f, true);
            fadeLabel.text = faded ? "Fade in" : "Fade out";
        }

        private void ToggleOverlay()
        {
            if (closed)
            {
                ShowStep(step);
                return;
            }
            StopAllCoroutines();
            closed = true;
            mask.Close();
            inputGuard.raycastTarget = false;
            fade.interactable = false;
            feedback.text = "Overlay closed";
            toggleLabel.text = "Open";
        }

        // None of the source Images needs a script. The event bubbles to the Canvas.
        public void OnPointerClick(PointerEventData eventData)
        {
            var hit = eventData.pointerPressRaycast.gameObject;
            if (hit != null && hit != inputGuard.gameObject)
                feedback.text = "Click received by " + hit.name;
        }
    }
}
