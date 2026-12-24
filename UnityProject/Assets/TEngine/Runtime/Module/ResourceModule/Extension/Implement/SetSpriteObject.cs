using System;
using System.Threading;
using UnityEngine;
using Object = UnityEngine.Object;
#if ODIN_INSPECTOR
using Sirenix.OdinInspector;
#endif

namespace TEngine
{
    [Serializable]
    public class SetSpriteObject : ISetAssetObject
    {

        private SpriteRenderer _spriteRenderer;
        private Sprite _sprite;
        private CancellationToken _cancellationToken;
        private Action<SpriteRenderer> _spriteCallback;
        public Object TargetObject { get; set; }
        public string Location { get; private set; }

        public void SetAsset(Object asset)
        {
            if (!_spriteRenderer || _cancellationToken.IsCancellationRequested) return;
            _spriteRenderer.sprite = _sprite = (Sprite)asset;
            _spriteCallback?.Invoke(_spriteRenderer);
        }

        public bool IsCanRelease() => !_spriteRenderer || _cancellationToken.IsCancellationRequested ||
            (_sprite && _spriteRenderer.sprite != _sprite);

        public void Clear()
        {
            _spriteRenderer = null;
            _spriteCallback = null;
            _cancellationToken = default;
            Location = null;
            _sprite = null;
            TargetObject = null;
        }

        public static SetSpriteObject Create(SpriteRenderer spriteRenderer, string location, Action<SpriteRenderer> callback = null, CancellationToken cancellationToken = default)
        {
            SetSpriteObject item = MemoryPool.Acquire<SetSpriteObject>();
            item._spriteRenderer = spriteRenderer;
            item.Location = location;
            item._cancellationToken = cancellationToken;
            item._spriteCallback = callback;
            item.TargetObject = spriteRenderer;
            return item;
        }
    }
}