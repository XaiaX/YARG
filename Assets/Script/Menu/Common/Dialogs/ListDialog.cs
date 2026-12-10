// pattern: Imperative Shell

using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using YARG.Core.Input;
using YARG.Menu.Navigation;
using YARG.Settings.Metadata;
using UnityEngine.Events;
using YARG.Helpers.Extensions;
using YARG.Menu.Persistent;

namespace YARG.Menu.Dialogs
{
    public class ListDialog : Dialog, ICanvasRaycastFilter
    {
        [Space]
        [SerializeField]
        private Transform _listContainer;
        [SerializeField]
        private ColoredButton _listButtonPrefab;

        private Action _onSettingsClosed;
        private RectTransform _settingsBack;

        public bool IsRaycastLocationValid(Vector2 point, Camera camera) =>
            _settingsBack == null || !RectTransformUtility.RectangleContainsScreenPoint(_settingsBack, point, camera);


        internal void BuildSettings(MetadataTab tab, RectTransform settingsArea,
            RectTransform settingsBack, NavigationGroup.SelectionAction selected, Action closed)
        {
            _settingsBack = settingsBack;
            // Cover the settings column while leaving its preview and description visible.
            Canvas.ForceUpdateCanvases();
            var panel = (RectTransform) Title.transform.parent;
            var root = (RectTransform) panel.parent;
            var corners = new Vector3[4];
            settingsArea.GetWorldCorners(corners);
            var min = root.InverseTransformPoint(corners[0]);
            var max = root.InverseTransformPoint(corners[2]);
            panel.anchorMin = panel.anchorMax = root.pivot;
            panel.pivot = Vector2.one * .5f;
            panel.anchoredPosition = (min + max) * .5f;
            panel.sizeDelta = max - min;
            var tint = transform.Find("Tint")?.GetComponent<Image>();
            if (tint != null) tint.color = new Color(0, 0, 0, .22f);

            ClearButtons();
            tab.BuildSettingTab(_listContainer, NavigationGroup);
            AddDialogButton("Menu.Common.Close", DialogManager.Instance.ClearDialog);
            var scroll = _listContainer.GetComponentInParent<ScrollRect>();

            NavigationGroup.SelectionChanged += (entry, origin) =>
            {
                selected(entry, origin);
                if (entry == null || scroll == null || origin == SelectionOrigin.Mouse ||
                    !entry.transform.IsChildOf(_listContainer)) return;
                Canvas.ForceUpdateCanvases();
                var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.viewport, entry.transform);
                var view = scroll.viewport.rect;
                float distance = bounds.max.y > view.yMax ? bounds.max.y - view.yMax :
                    bounds.min.y < view.yMin ? bounds.min.y - view.yMin : 0;
                float range = scroll.content.rect.height - view.height;
                if (range > 0) scroll.verticalNormalizedPosition += distance / range;
            };
            _onSettingsClosed = closed;
            EnableBack();
            NavigationGroup.SelectAt(null);
            NavigationGroup.SelectFirst();
        }

        internal void EnableBack()
        {
            var entries = GetNavigationScheme().Entries.ToList();
            entries.Add(new NavigationScheme.Entry(MenuAction.Red, "Menu.Common.Back", DialogManager.Instance.ClearDialog));
            Navigator.Instance.PopScheme();
            Navigator.Instance.PushSchemeImmediate(new NavigationScheme(entries, null));
        }

        internal void SelectSetting(int index) => NavigationGroup.SelectAt(index, SelectionOrigin.Navigation);

        protected override void OnBeforeClose()
        {
            base.OnBeforeClose();
            _onSettingsClosed?.Invoke();
        }

        public ColoredButton AddListButton(string text, UnityAction handler = null, bool closeOnClick = true,
            bool ensureNavigatable = false)
        {
            var button = AddListEntry(_listButtonPrefab);
            if (ensureNavigatable && button.GetComponentInChildren<NavigatableBehaviour>() == null)
                RuntimeNavigatable.Attach(button.gameObject, button.OnClick.Invoke);
            RegisterNavigatable(button);

            button.Text.text = text;
            if (closeOnClick)
            {
                if (handler != null)
                {
                    button.OnClick.AddListener(() =>
                    {
                        handler();
                        DialogManager.Instance.ClearDialog();
                    });
                }
                else
                {
                    button.OnClick.AddListener(() => DialogManager.Instance.ClearDialog());
                }
            }
            else if (handler != null)
            {
                button.OnClick.AddListener(handler);
            }

            return button;
        }

        public T AddListEntry<T>(T prefab, bool registerNavigatable = false)
            where T : UnityEngine.Object
        {
            var entry = Instantiate(prefab, _listContainer);
            if (registerNavigatable)
                RegisterNavigatable(entry as Component);
            return entry;
        }

        public void ClearList()
        {
            _listContainer.DestroyChildren();
        }

        public override void ClearDialog()
        {
            base.ClearDialog();

            ClearList();
        }
    }
}
