using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using YARG.Localization;
using YARG.Menu;

namespace YARG.Settings.Preview
{
    internal sealed class TrackPreviewInteraction : MonoBehaviour, IPointerClickHandler
    {
        private FakeTrackPlayer _player;
        private RawImage _image;
        private ColoredButton _button;
        private RenderTexture _still;
        private Texture _live;

        internal void Bind(FakeTrackPlayer player, RawImage image, GameObject buttonPrefab)
        {
            _player = player;
            _image = image;
            _image.raycastTarget = true;
            if (buttonPrefab == null || _button != null) return;
            _button = Instantiate(buttonPrefab, image.transform, false).GetComponent<ColoredButton>();
            var rect = (RectTransform)_button.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            rect.sizeDelta = new Vector2(152f, 36f);
            rect.anchoredPosition = new Vector2(12f, 12f);
            _button.Text.text = Localize.Key("Menu.Settings.PausePreview");
            _button.OnClick.AddListener(TogglePause);
        }

        internal void SetLiveTexture(RenderTexture live)
        {
            _live = live;
            if (_still == null) _image.texture = live;
        }

        private void TogglePause()
        {
            if (_player == null) return;
            if (_still != null)
            {
                Resume();
                return;
            }
            if (_image.texture is not RenderTexture live || !live.IsCreated()) return;
            _live = live;
            _still = RenderTexture.GetTemporary(live.width, live.height, 0, live.format);
            Graphics.Blit(live, _still);
            _image.texture = _still;
            _player.PreviewPaused = true;
            _button.Text.text = Localize.Key("Menu.Settings.ResumePreview");
        }

        private void Resume()
        {
            if (_still == null) return;
            if (_image != null) _image.texture = _live;
            if (_player != null) _player.PreviewPaused = false;
            RenderTexture.ReleaseTemporary(_still);
            _still = null;
            if (_button != null) _button.Text.text = Localize.Key("Menu.Settings.PausePreview");
        }

        private void OnDisable() => Resume();

        public void OnPointerClick(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || _image == null || _player == null) return;
            var rect = _image.rectTransform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, e.position, e.pressEventCamera, out var local)) return;
            var normalized = Rect.PointToNormalized(rect.rect, local);
            _player.InspectFretAt(Rect.NormalizedToPoint(_image.uvRect, normalized));
        }
    }
}
