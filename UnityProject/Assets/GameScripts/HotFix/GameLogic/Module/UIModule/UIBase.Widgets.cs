using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using TEngine;
using UnityEngine.UIElements;

namespace GameLogic
{
    public partial class UIBase
    {
        // The caller's list exposes only active entries. Hidden spares belong to
        // this owner and this list, never to a global pool.
        private sealed class Batch
        {
            internal readonly Stack<UIWidget> Hidden = new();
            internal int Version;
        }
        private readonly Dictionary<object, Batch> _spares = new();

        public T CreateWidget<T>(string name, bool visible = true) where T : UIWidget, new() =>
            CreateWidget<T>(Root, name, visible);

        public T CreateWidget<T>(VisualElement parent, string name, bool visible = true) where T : UIWidget, new() =>
            CreateWidget<T>(parent.Q(name), visible);

        public T CreateWidget<T>(VisualElement element, bool visible = true) where T : UIWidget, new() =>
            Attach<T>(element, false, visible, AssetName);

        private T Attach<T>(VisualElement node, bool owns, bool visible, string location, Action release = null)
            where T : UIWidget, new()
        {
            if (IsDestroyed || node == null)
            {
                release?.Invoke();
                if (owns) node?.RemoveFromHierarchy();
                throw new InvalidOperationException($"Cannot create {typeof(T).Name} under {GetType().Name} ({location})");
            }
            var widget = new T { AssetName = location };
            try
            {
                widget.Initialize(node, this, owns, visible, release);
                return widget;
            }
            catch { widget.Destroy(); throw; }
        }

        public T CreateWidget<T>(WidgetTemplate template, VisualElement parent = null, bool visible = true)
            where T : UIWidget, new() =>
            CreateWidgetByPrefab<T>(template.Source, parent ?? template.Container, visible);

        public T CreateWidgetByPrefab<T>(VisualTreeAsset prefab, VisualElement parent = null, bool visible = true)
            where T : UIWidget, new() => Instantiate<T>(prefab, parent ?? Root, visible, prefab ? prefab.name : typeof(T).Name, null);

        private T Instantiate<T>(VisualTreeAsset source, VisualElement parent, bool visible, string location, Action release)
            where T : UIWidget, new()
        {
            if (!source) throw new InvalidOperationException("UXML not found: " + location);
            if (IsDestroyed || parent == null)
            {
                release?.Invoke();
                throw new InvalidOperationException($"Invalid parent for {typeof(T).Name} ({location})");
            }
            TemplateContainer element;
            try
            {
                element = source.Instantiate();
                element.pickingMode = PickingMode.Ignore;
                parent.Add(element);
            }
            catch { release?.Invoke(); throw; }
            var result = Attach<T>(element, true, visible, location, release);
            if (ToolkitHost.Active) ToolkitHost.Active.ApplyInsets(UnityEngine.Screen.safeArea);
            return result;
        }

        public T CreateWidgetByPath<T>(VisualElement parent, string assetLocation, bool visible = true)
            where T : UIWidget, new()
        {
            var loader = UIModule.Resource;
            var source = loader.Load<VisualTreeAsset>(assetLocation);
            return Instantiate<T>(source, parent, visible, assetLocation, () => loader.Release(source));
        }

        public async UniTask<T> CreateWidgetByPathAsync<T>(VisualElement parent, string assetLocation, bool visible = true)
            where T : UIWidget, new()
        {
            var loader = UIModule.Resource;
            var source = await loader.LoadAsync<VisualTreeAsset>(assetLocation, Lifetime);
            if (IsDestroyed)
            {
                if (source) loader.Release(source);
                return null;
            }
            return Instantiate<T>(source, parent, visible, assetLocation, () => loader.Release(source));
        }

        public T CreateWidgetByType<T>(VisualElement parent, bool visible = true) where T : UIWidget, new() =>
            CreateWidgetByPath<T>(parent, typeof(T).Name, visible);

        public UniTask<T> CreateWidgetByTypeAsync<T>(VisualElement parent, bool visible = true)
            where T : UIWidget, new() => CreateWidgetByPathAsync<T>(parent, typeof(T).Name, visible);

        public void AdjustIconNum<T>(List<T> listIcon, int number, VisualElement parentTrans,
            WidgetTemplate prefab = null, string assetPath = "") where T : UIWidget, new()
        {
            var spare = Shrink(listIcon, number).Hidden;
            while (listIcon.Count < number)
            {
                var widget = Reuse<T>(spare) ?? (prefab != null ? CreateWidget<T>(prefab, parentTrans)
                    : CreateWidgetByPath<T>(parentTrans, string.IsNullOrEmpty(assetPath) ? typeof(T).Name : assetPath));
                listIcon.Add(widget);
            }
        }

        public void AsyncAdjustIconNum<T>(List<T> listIcon, int tarNum, VisualElement parentTrans,
            WidgetTemplate prefab = null, string assetPath = "", int maxNumPerFrame = 5,
            Action<T, int> updateAction = null) where T : UIWidget, new()
        {
            Adjust().Forget();
            async UniTask Adjust()
            {
                var batch = Shrink(listIcon, tarNum);
                int version = batch.Version;
                var spare = batch.Hidden;
                for (int i = 0; i < tarNum && !IsDestroyed && version == batch.Version; i++)
                {
                    if (i == listIcon.Count)
                    {
                        var widget = Reuse<T>(spare) ?? (prefab != null ? CreateWidget<T>(prefab, parentTrans)
                            : await CreateWidgetByPathAsync<T>(parentTrans, string.IsNullOrEmpty(assetPath) ? typeof(T).Name : assetPath));
                        if (IsDestroyed || version != batch.Version)
                        {
                            widget?.Destroy();
                            return;
                        }
                        listIcon.Add(widget);
                    }
                    updateAction?.Invoke(listIcon[i], i);
                    if (!IsDestroyed && (i + 1) % Math.Max(1, maxNumPerFrame) == 0) await UniTask.NextFrame(cancellationToken: Lifetime).SuppressCancellationThrow();
                }
            }
        }

        private Batch Shrink<T>(List<T> active, int count) where T : UIWidget
        {
            if (active == null) throw new ArgumentNullException(nameof(active));
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            if (IsDestroyed) throw new ObjectDisposedException(GetType().Name);
            if (!_spares.TryGetValue(active, out var batch)) _spares.Add(active, batch = new Batch());
            batch.Version++;
            active.RemoveAll(w => w == null || w.IsDestroyed);
            while (active.Count > count)
            {
                var item = active[^1];
                active.RemoveAt(active.Count - 1);
                item.Visible = false;
                batch.Hidden.Push(item);
            }
            return batch;
        }

        private static T Reuse<T>(Stack<UIWidget> spare) where T : UIWidget
        {
            while (spare.Count != 0)
            {
                var item = (T)spare.Pop();
                if (item.IsDestroyed) continue;
                item.Visible = true;
                return item;
            }
            return null;
        }
    }
}
