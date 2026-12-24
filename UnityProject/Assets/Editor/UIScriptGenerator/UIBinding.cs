using System.Collections.Generic;
using UnityEngine;

namespace TEngine.Editor.UI
{
    // Editor-only asset. The GUID stays stable across file moves.
    public sealed class UIBinding : ScriptableObject
    {
        public string sourceGuid;
        public string className;
        public string location;
        public bool isWidget;
        public List<NodeRule> nodes = new();
    }
}
