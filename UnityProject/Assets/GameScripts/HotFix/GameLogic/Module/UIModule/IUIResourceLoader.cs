using System.Threading;
using Cysharp.Threading.Tasks;
using TEngine;
using UnityEngine;

namespace GameLogic
{
    public interface IUIResourceLoader
    {
        T Load<T>(string location, string package = "") where T : Object;
        UniTask<T> LoadAsync<T>(string location, CancellationToken token = default, string package = "") where T : Object;
        void Release(Object asset);
    }

    public sealed class UIResourceLoader : IUIResourceLoader
    {
        private readonly IResourceModule _resources = ModuleSystem.GetModule<IResourceModule>();
        public T Load<T>(string location, string package = "") where T : Object =>
            _resources.LoadAsset<T>(location, package);
        public UniTask<T> LoadAsync<T>(string location, CancellationToken token = default, string package = "") where T : Object =>
            _resources.LoadAssetAsync<T>(location, token, package);
        public void Release(Object asset) => _resources.UnloadAsset(asset);
    }
}
