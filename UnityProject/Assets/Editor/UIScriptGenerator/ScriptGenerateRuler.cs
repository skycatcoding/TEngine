using System;

namespace TEngine.Editor.UI
{
    [Serializable]
    public class ScriptGenerateRuler
    {
        public string prefix = "m_";
        public string elementType = "VisualElement";
        public bool isUIWidget;
        public bool isTemplate;
        public string widgetPattern = "{Name}Widget";
        public bool generateEvent;
        public bool asyncCallback;
        public string callbackPattern = "On{Name}Changed";
    }

    public enum EventBinding { Inherit, Disabled, Sync, Async }
    public enum NodeBinding { Inherit, Element, Widget, Template }

    [Serializable]
    public class NodeRule
    {
        public string node;
        public NodeBinding mode;
        public string widgetType;
        public EventBinding events;
        public string callback;
    }
}
