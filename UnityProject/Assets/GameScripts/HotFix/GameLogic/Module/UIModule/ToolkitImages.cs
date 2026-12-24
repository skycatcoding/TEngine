using System;
using System.Runtime.CompilerServices;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

namespace GameLogic
{
    public static class ToolkitImages
    {
        private sealed class Request
        {
            public IUIResourceLoader Loader;
            public Sprite Sprite;
            public int Version;
            public void Clear()
            {
                if (Sprite) Loader.Release(Sprite);
                Sprite = null;
            }
        }

        private static readonly ConditionalWeakTable<VisualElement, Request> Images = new();
        private static readonly ConditionalWeakTable<VisualElement, Request> Backgrounds = new();

        public static void SetSprite(this Image image, string location) => Apply(image, location, false).Forget();
        public static void SetBackground(this VisualElement node, string location) => Apply(node, location, true).Forget();

        private static async UniTask Apply(VisualElement node, string location, bool background)
        {
            var table = background ? Backgrounds : Images;
            var request = table.GetOrCreateValue(node);
            int version = ++request.Version;
            var loader = UIModule.Resource;
            var sprite = string.IsNullOrEmpty(location) ? null : await loader.LoadAsync<Sprite>(location);
            if (request.Version != version)
            {
                if (sprite) loader.Release(sprite);
                return;
            }
            if (!string.IsNullOrEmpty(location) && !sprite)
            {
                Debug.LogError($"[UI] Failed to load sprite {location} for {node.name}");
                return;
            }
            if (background) node.style.backgroundImage = sprite ? new StyleBackground(sprite) : StyleKeyword.None;
            else ((Image)node).sprite = sprite;
            request.Clear();
            request.Loader = loader;
            request.Sprite = sprite;
        }

        internal static void ReleaseTree(VisualElement node)
        {
            Release(Images, node);
            Release(Backgrounds, node);
            foreach (var child in node.Children()) ReleaseTree(child);
        }

        private static void Release(ConditionalWeakTable<VisualElement, Request> table, VisualElement node)
        {
            if (!table.TryGetValue(node, out var value)) return;
            table.Remove(node);
            value.Version++;
            value.Clear();
        }
    }
}
