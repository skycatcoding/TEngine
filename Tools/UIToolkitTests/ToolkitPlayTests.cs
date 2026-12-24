using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using GameLogic;
using Launcher;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;
using Languages = TEngine.Localization.LocalizationManager;

namespace TEngine.Editor.UI
{
    [InitializeOnLoad]
    public static partial class ToolkitPlayTests
    {
        const string State = "TEngine.UITest";
        static bool started;
        static double deadline;
        static ToolkitPlayTests()
        {
            if (SessionState.GetInt(State, 0) != 0) Hook();
        }
        static void Hook()
        {
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
            deadline = EditorApplication.timeSinceStartup + 100;
        }
        public static void Run()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Batch only");
            ToolkitBuildTests.Guard();
            ScriptGenerator.ValidateAll();
            EditorSceneManager.OpenScene("Assets/Scenes/main.unity");
            SessionState.SetInt(State, 1);
            Hook();
            EditorApplication.EnterPlaymode();
        }
        static void Poll()
        {
            int state = SessionState.GetInt(State, 0);
            if (EditorApplication.timeSinceStartup > deadline)
            {
                Debug.LogError("FAIL timeout");
                EditorApplication.Exit(2);
                return;
            }
            if (state != 1 || started || !Application.isPlaying || !UIModule.IsValid ||
                !UIModule.Instance.GetTopWindow().EndsWith("BattleMainUI") || UIModule.Instance.IsAnyLoading()) return;
            started = true;
            Execute().Forget();
        }
        static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("FAIL " + label);
            Debug.Log("PASS " + label);
        }
        static async UniTask Frames(int count)
        {
            while (count-- > 0) await UniTask.NextFrame();
        }
        static async UniTask Execute()
        {
            try
            {
                await Frames(12);
                var host = ToolkitHost.Active;
                var ui = UIModule.Instance;
                var root = host.Root;
                Check(Object.FindObjectsOfType<UIDocument>().Length == 1 && root.childCount == 5 &&
                    root.Children().All(x => x.pickingMode == PickingMode.Ignore), "W01 shared root");
                var player = root.Q<TemplateContainer>("m_itemRoleInfo");
                var boss = root.Q<TemplateContainer>("m_itemMonsterInfo");
                Check(player != null && boss != null && player.Q<Label>("m_tmpHpValue").text=="HP:" &&
                    boss.Q<Label>("m_tmpHpValue").text.Contains("BOSS"), "R04 battle bindings");
                Debug.Log("TEST layout "+root.layout+" player "+player.layout+" template "+player.templateSource);
                Check(player.templateSource && player.layout.width>0 && player.resolvedStyle.display == DisplayStyle.Flex, "W03 visible static");
                Check(player.Q("m_goHpFill").resolvedStyle.backgroundImage.texture != null ||
                    player.Q("m_goHpFill").resolvedStyle.backgroundImage.sprite != null, "R06 local sprite");
                await Frames(10);
                var login = Type.GetType("GameLogic.LoginUI, GameLogic", true);
                ui.ShowUI(login);
                await Frames(5);
                Check(root.Q<Button>("m_btnLogin")?.text=="登录" && root.Q<TextField>("m_inputPassword").isPasswordField, "R04 login");
                await Frames(5);
                ui.CloseUI(login);
                var test = Type.GetType("GameLogic.TestUI, GameLogic", true);
                ui.ShowUIAsync(test);
                await Frames(10);
                Check(root.Q("m_goTest") != null, "R04 test");
                ui.CloseUI(test);
                await More(host, ui);
                Debug.Log("PASS PLAY ALL");
                SessionState.SetInt(State, 2);
            }
            catch (Exception ex)
            {
                Debug.LogError(ex.ToString());
                SessionState.SetInt(State, 3);
            }
            // Exit on the editor loop, outside the player update that ran the assertions.
            EditorApplication.update -= Poll;
            EditorApplication.delayCall += () =>
            {
                int status = SessionState.GetInt(State, 3) - 2;
                SessionState.EraseInt(State);
                EditorApplication.Exit(status);
            };
        }

        sealed class Item : UIWidget<int>
        {
            public int Refreshes, Ticks;
            protected override void OnRefresh() { Refreshes++; }
            protected override void OnUpdate() { Ticks++; }
            protected override void OnDestroy() { destroyed.Add(this); }
        }
        static readonly List<GameLogic.UIBase> destroyed = new();
        [Window(UILayer.Top)]
        sealed class Sample : UIWindow
        {
            public int Ticks, Created, Refreshed, Clicks, Layouts, Signals;
            public Item Child;
            public WidgetTemplate Template;
            public Button Btn;
            public Label Auto, Manual;
            protected override void ScriptGenerator()
            {
                var node = Root.Q<TemplateContainer>("m_itemRoleInfo");
                Template = new WidgetTemplate(node);
                Child = CreateWidget<Item>(Root.Q("m_itemMonsterInfo"));
                Btn = new Button { text = "Probe" };
                Root.Add(Btn);
                Btn.clicked += Click;
                Root.Add(Auto = new Label("UI_TEST_TERM"));
                Auto.AddToClassList("localize");
                Root.Add(Manual = new Label("UI_TEST_TERM"));
                Root.Add(new Label("parent") { name = "m_tmpHpValue" });
                Check(Require(Root.Q<Label>("m_tmpHpValue"),"m_tmpHpValue","sample").text=="parent","G05 scoped query");
            }
            void Click() => Clicks++;
            protected override void UnbindGeneratedEvents() { if (Btn != null) Btn.clicked -= Click; }
            protected override void RegisterEvent()
            {
                AddUIEvent(972531, () => Signals++);
                RegisterLayoutChanged(Btn, e => { if (e.newRect.width > 0) Layouts++; });
            }
            protected override void OnCreate()
            {
                Check(Child.IsPrepare && Child.OwnerWindow==this && !Child.IsDestroyed, "W03 child before parent");
                Created++;
            }
            protected override void OnRefresh() { Refreshed++; }
            protected override void OnUpdate() { Ticks++; }
            protected override void OnDestroy() { destroyed.Add(this); }
        }
        [Window(UILayer.Top, fullScreen:true, hideTimeToClose:0)] sealed class Cover : UIWindow {}
        [Window(9, hideTimeToClose:-1)] sealed class Extra : UIWindow {}
        sealed class Late : UIWindow {}
        sealed class Broken : UIWindow
        {
            public static bool Fail;
            protected override void ScriptGenerator()
            {
                if (Fail) Require(Root.Q<Button>("missing"), "missing", "Body/missing");
            }
        }
        sealed class Loader : IUIResourceLoader
        {
            public int Held;
            public bool Missing;
            public UniTaskCompletionSource<VisualTreeAsset> Delayed;
            public Dictionary<string, UniTaskCompletionSource<Sprite>> Sprites = new();
            public T Load<T>(string name, string package="") where T:Object
            {
                if (Missing) return null;
                var tree = AssetDatabase.LoadAssetAtPath<T>("Assets/AssetRaw/UI/BattleMainUI/BattleMainUI.uxml");
                if (tree) Held++;
                return tree;
            }
            public async UniTask<T> LoadAsync<T>(string name, CancellationToken token=default, string package="") where T:Object
            {
                if (typeof(T)==typeof(Sprite))
                {
                    Held++;
                    var request = new UniTaskCompletionSource<Sprite>();
                    Sprites.Add(name, request);
                    return await request.Task as T;
                }
                if (Delayed != null)
                {
                    Held++;
                    return await Delayed.Task as T;
                }
                return Load<T>(name);
            }
            public void Release(Object asset) { if (asset) Held--; }
        }
        static void Submit(Button button)
        {
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = button;
            button.SendEvent(evt);
        }
        static async UniTask More(ToolkitHost host, UIModule ui)
        {
            var root = host.Root;
            var panel = host.Document.panelSettings;
            var font = panel.textSettings.defaultFontAsset;
            var fallback = panel.textSettings.fallbackFontAssets[0];
            Check(panel.themeStyleSheet && font && fallback && !font.HasCharacter('中') &&
                fallback.HasCharacter('中', false, true) && root.Q<Label>("m_tmpHpValue").resolvedStyle.fontSize > 10, "R01 theme and CJK");
            var settings = Object.Instantiate(host.Settings);
            var copy = Object.Instantiate(panel);
            foreach (var mode in new[]{ToolkitSettings.Direction.Automatic,ToolkitSettings.Direction.Landscape,ToolkitSettings.Direction.Portrait})
            {
                settings.direction = mode;
                foreach (var width in new[]{720,1920})
                {
                    settings.Configure(copy,width,1080);
                    bool wide = mode==ToolkitSettings.Direction.Landscape || mode==ToolkitSettings.Direction.Automatic && width>1080;
                    Check(copy.referenceResolution==(wide?settings.landscape:settings.portrait) &&
                        copy.match==(wide?settings.landscapeMatch:settings.portraitMatch),"R03 "+mode+" "+width);
                }
            }
            Object.Destroy(settings);
            Object.Destroy(copy);
            Check(ToolkitHost.Margins(new Rect(10,20,270,530),new Vector2(300,600),new Vector2(600,1200)) ==
                new Vector4(20,100,40,40), "R03 scale & Y");
            var safe = root.Q("m_rectContainer");
            var nested = safe.Q("m_goTopInfo");
            nested.AddToClassList("safe-area-left");
            UIModule.SimulateIPhoneXNotchScreen();
            var first = safe.style.paddingLeft.value.value;
            UIModule.SimulateIPhoneXNotchScreen();
            Check(first>0 && Math.Abs(first-safe.style.paddingLeft.value.value)<0.01f && nested.style.paddingLeft.value.value==0 &&
                safe.parent.style.paddingLeft.value.value==0,"R03 no double padding");
            UIModule.ApplyScreenSafeRect(Screen.safeArea);
            Check(safe.style.paddingLeft.value.value==0,"R03 restore");
            var layer = host.Layer(9);
            Check(root.childCount==6 && root[5]==layer && layer.pickingMode==PickingMode.Ignore, "W01 custom layer");
            host.BlockInput(true);
            Check(root[6].name=="DebuggerInputBlock","R04 debugger blocker");
            host.BlockInput(false);
            host.Document.enabled=false;
            await Frames(2);
            host.Document.enabled=true;
            await Frames(3);
            root = host.Root;
            Check(host.Document.rootVisualElement==root && root.Q("m_rectContainer")==safe, "W01 reconnect");
            LauncherMgr.RefreshProgress(.7f);
            Check(Math.Abs(root.Q<ProgressBar>("m_scrollBarProgress").value-.7f)<.01f,"R04 launcher progress");
            int hits=0;
            LauncherMgr.ShowMessageBox("one",()=>hits+=2);
            LauncherMgr.ShowMessageBox("two",()=>hits++);
            Check(root.Q<Label>("m_textDesc").text=="two","R04 launcher text");
            Submit(root.Q<Button>("m_btnConfirm"));
            Check(hits==1 && LauncherMgr.GetActiveUI<LoadTipsUI>()==null,"R04 launcher dispatch");
            LauncherMgr.HideAllUI();
            var log = Type.GetType("GameLogic.LogUI, GameLogic",true);
            ui.ShowUI(log,"stack 1");
            ui.ShowUI(log,"stack 2");
            var close=root.Q<Button>("m_btnClose");
            Submit(close);
            Check(root.Q<Label>("m_textError").text=="stack 1","R04 log previous");
            Submit(close);
            Check(!ui.HasWindow(log),"R04 log close");
            var real = UIModule.Resource;
            var mock = new Loader();
            UIModule.Resource=mock;
            var source = new TEngine.Localization.LanguageSourceData();
            source.AddLanguage("English","en");
            source.AddLanguage("French","fr");
            var term=source.AddTerm("UI_TEST_TERM");
            term.SetTranslation(0,"Hello");
            term.SetTranslation(1,"Bonjour");
            Languages.Sources.Insert(0,source);
            Languages.SetLanguageAndCode("English","en",false,true);
            var w=await ui.ShowUIAsyncAwait<Sample>("value",17);
            await Frames(4);
            Check(w!=null && w.UserDatas.Length==2 && (string)w.UserData=="value" && w.Layouts>0 && w.Ticks>0, "W02 params and R03 layout");
            for(int i=0;i<4;i++)
            {
                bool french=i%2==0;
                Languages.SetLanguageAndCode(french?"French":"English",french?"fr":"en",false,true);
                await Frames(3);
                Check(w.Auto.text==(french?"Bonjour":"Hello") && w.Manual.text=="UI_TEST_TERM" &&
                    Languages.GetTranslation("UI_TEST_TERM")==w.Auto.text, "R02 language "+i);
            }
            var node=w.Root.Q<TemplateContainer>("m_itemRoleInfo");
            var one=w.CreateWidget<Item>(w.Template);
            var other = new VisualElement();
            w.Root.Add(other);
            var two=w.CreateWidget<Item>(w.Template,other);
            Check(node.resolvedStyle.display==DisplayStyle.None && one.Root.parent==node.parent && two.Root.parent==other &&
                one.Root != two.Root && one.Refreshes==0 && one.Ticks==0,"W03 placeholders and parents");
            one.Refresh();
            Check(one.Refreshes==0 && typeof(Item).GetProperty("UserData")==null, "W04 no data");
            one.SetData(1); one.Refresh(); two.SetData(3);
            Check(one.Refreshes==2 && two.Refreshes==1 && one.Data==1 && two.Data==3, "W04 independent data");
            two.Visible=false;
            await Frames(2);
            int ticks=one.Ticks;
            ui.ShowUI<Cover>();
            await Frames(3);
            Check(!w.Visible && one.Ticks==ticks && !one.IsVisibleInHierarchy,"W06 covered");
            ui.ShowUI(typeof(Sample),"new");
            await Frames(3);
            Check(w.Visible && one.Ticks>ticks && !two.IsVisibleInHierarchy && w.Created==1 && w.Refreshed==2 &&
                ui.GetTopWindow((int)UILayer.Top)==typeof(Sample).FullName,"W01 reorder");
            ui.HideUI<Cover>(); ui.ShowUI<Extra>(); ui.HideUI(typeof(Extra));
            Check(!ui.HasWindow<Extra>() && !ui.HasWindow<Cover>(),"W07 immediate");
            var items=new List<Item>();
            w.AdjustIconNum(items,10,other,w.Template);
            var saved=items.ToArray();
            w.AdjustIconNum(items,6,other,w.Template);
            Check(items.Count==6 && !saved[6].Visible,"W05 shrink");
            w.AdjustIconNum(items,8,other,w.Template);
            Check(items.Count==8 && items[6]==saved[6] && items[7].Visible,"W05 grow");
            w.AdjustIconNum(items,0,other,w.Template);
            w.AsyncAdjustIconNum(items,11,other,w.Template,maxNumPerFrame:2,updateAction:(v,i)=>v.SetData(i));
            Check(items.Count==2,"W05 per frame");
            await Frames(8);
            Check(items.Count==11 && items[10].Data==10 && items[0]==saved[0],"W05 async completed");
            var overlapping=new List<Item>();
            w.AsyncAdjustIconNum(overlapping,5,other,w.Template,maxNumPerFrame:1);
            w.AdjustIconNum(overlapping,0,other,w.Template);
            await Frames(3);
            Check(overlapping.Count==0, "W05 superseded batch");
            var byPath=w.CreateWidgetByPath<Item>(other,"Item");
            var byType=await w.CreateWidgetByTypeAsync<Item>(other);
            byPath.Destroy(); byPath.Destroy(); byType.Destroy();
            Check(mock.Held==1 && destroyed.Count(x=>x==byPath)==1,"W07 manual release");
            var listView = new ListView(new[]{"a","b"},24,()=>new Label(),(e,i)=>((Label)e).text="row"+i);
            listView.style.height=60;
            w.Root.Add(listView);
            await Frames(4);
            Check(listView.GetRootElementForIndex(0)!=null,"W05 native ListView");

            for(int i=0;i<3;i++)
            {
                ui.HideUI<Sample>();
                Check(w.IsHide && !w.Visible && w.HideTimeToClose==10,"W07 retained");
                ui.ShowUIAsync<Sample>("again");
            }
            Sample returned=null;
            ui.GetUIAsync<Sample>(v=>returned=v);
            Submit(w.Btn);
            GameEvent.Send(972531);
            Check(w.Created==1 && w.Clicks==1 && w.Signals==1 && returned==w &&
                await ui.GetUIAsyncAwait<Sample>()==w,"W08 one dispatch");
            var image=new Image();
            one.Root.Add(image);
            var texture=new Texture2D(8,8);
            var a=Sprite.Create(texture,new Rect(0,0,4,4),Vector2.zero);
            var b=Sprite.Create(texture,new Rect(4,4,4,4),Vector2.zero);
            image.SetSprite("A"); image.SetSprite("B");
            mock.Sprites["B"].TrySetResult(b); mock.Sprites["A"].TrySetResult(a);
            Check(image.sprite==b && mock.Held==2,"W10 reverse order");
            image.SetBackground("C");
            mock.Sprites["C"].TrySetResult(a);
            Check(image.style.backgroundImage.value.sprite==a,"W10 background");
            image.SetSprite("D"); one.Destroy();
            mock.Sprites["D"].TrySetResult(a);
            Check(mock.Held==1 && image.sprite!=a,"W10 late sprite");
            Object.Destroy(a); Object.Destroy(b); Object.Destroy(texture);
            var errors = new List<Exception>();
            void Observe(Exception error) => errors.Add(error);
            UniTaskScheduler.UnobservedTaskException += Observe;
            mock.Missing=true;
            var fail1=await ui.ShowUIAsyncAwait<Broken>();
            mock.Missing=false;
            Broken.Fail=true;
            var fail2=await ui.ShowUIAsyncAwait<Broken>();
            Broken.Fail=false;
            await Frames(2);
            UniTaskScheduler.UnobservedTaskException -= Observe;
            Check(fail1==null && fail2==null && !ui.HasWindow<Broken>() && mock.Held==1 && errors.Count==2 &&
                errors[0].Message.Contains("Broken") && errors[1].Message.Contains("Body/missing"),"W09 missing resource and node");
            Check(await ui.ShowUIAsyncAwait<Broken>()!=null,"W09 reopen");
            ui.CloseUI<Broken>();
            var tree=AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/AssetRaw/UI/TestUI/TestUI.uxml");
            mock.Delayed=new UniTaskCompletionSource<VisualTreeAsset>();
            var pending=ui.ShowUIAsyncAwait<Late>();
            Check(ui.IsAnyLoading(),"W02 loading");
            ui.CloseUI<Late>();
            mock.Delayed.TrySetResult(tree); mock.Delayed=null;
            Check(await pending==null && mock.Held==1,"W09 late window");
            ui.CloseAllWithOut(w);
            var before=w.Layouts;
            mock.Delayed=new UniTaskCompletionSource<VisualTreeAsset>();
            var lateList=new List<Item>();
            w.AsyncAdjustIconNum(lateList,3,other);
            ui.CloseUI<Sample>();
            mock.Delayed.TrySetResult(tree); mock.Delayed=null;
            await Frames(3);
            Check(lateList.Count==0 && mock.Held==0 && destroyed.Last()==w && items.All(x=>x.IsDestroyed), "W05 W08 close while loading");
            GameEvent.Send(972531);
            Languages.SetLanguageAndCode("French","fr",false,true);
            host.Layer(1).Add(w.Btn);
            Submit(w.Btn);
            await Frames(3);
            Check(w.Clicks==1 && w.Layouts==before && w.Auto.text=="Hello" && w.Signals==1, "W08 detached events");
            w.Btn.RemoveFromHierarchy();
            Languages.Sources.Remove(source);
            var cached=await ui.ShowUIAsyncAwait<Sample>();
            ui.HideUI<Sample>();
            var until=Time.realtimeSinceStartup+12;
            while(!cached.IsDestroyed && Time.realtimeSinceStartup<until) await Frames(1);
            Check(cached.IsDestroyed && !ui.HasWindow<Sample>() && mock.Held==0,"W07 timed expiry");
            ui.CloseAll();
            UIModule.Resource=real;
        }
    }
}
