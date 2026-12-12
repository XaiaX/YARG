// pattern: Imperative Shell

using System.Linq;
using UnityEngine;
using YARG.Core.Input;
using YARG.Menu.Navigation;
using UnityEngine.Events;
using YARG.Helpers.Extensions;
using YARG.Menu.Persistent;

namespace YARG.Menu.Dialogs
{
    public class ListDialog : Dialog
    {
        [Space]
        [SerializeField]
        private Transform _listContainer;
        [SerializeField]
        private ColoredButton _listButtonPrefab;

        internal void EnableBack()
        {
            var entries = GetNavigationScheme().Entries.ToList();
            entries.Add(new NavigationScheme.Entry(MenuAction.Red, "Menu.Common.Back", DialogManager.Instance.ClearDialog));
            Navigator.Instance.PopScheme();
            Navigator.Instance.PushSchemeImmediate(new NavigationScheme(entries, null));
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
