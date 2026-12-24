using UnityEngine;

namespace TEngine
{
    [CreateAssetMenu(menuName = "TEngine/UI Toolkit/Display settings")]
    public sealed class ToolkitSettings : ScriptableObject
    {
        public enum Direction { Portrait, Landscape, Automatic }
        public Direction direction;
        public Vector2Int portrait = new(750, 1334);
        public Vector2Int landscape = new(1920, 1080);
        [Range(0, 1)] public float portraitMatch;
        [Range(0, 1)] public float landscapeMatch = 1;
        public bool safeArea = true;

        public void Configure(UnityEngine.UIElements.PanelSettings panel, int width, int height)
        {
            bool wide = direction == Direction.Landscape ||
                        (direction == Direction.Automatic && width > height);
            panel.scaleMode = UnityEngine.UIElements.PanelScaleMode.ScaleWithScreenSize;
            panel.screenMatchMode = UnityEngine.UIElements.PanelScreenMatchMode.MatchWidthOrHeight;
            panel.referenceResolution = wide ? landscape : portrait;
            panel.match = wide ? landscapeMatch : portraitMatch;
        }
    }
}
