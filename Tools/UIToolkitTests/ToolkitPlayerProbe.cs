#if !UNITY_EDITOR
using System;
using System.IO;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

namespace GameLogic
{
    partial class BattleMainUI
    {
        protected override void OnCreate() => Probe().Forget();
        class Card : UIWidget<int>
        {
            public int Value;
            protected override void OnRefresh() { Value=Data; }
        }
        async UniTask Probe()
        {
            try
            {
                Debug.Log("PLAYER TEST start HybridCLR");
                var ui = UIModule.Instance;
                var host = TEngine.ToolkitHost.Active;
                var panel = host.Document.panelSettings;
                var rt = new RenderTexture(750,1334,24);
                rt.Create();
                panel.targetTexture = rt;
                for(int i=0;i<20;i++) await UniTask.NextFrame();
                if (Root.Q<Label>("m_tmpHpValue")==null || Root.Q("m_goHpFill").layout.width<=0)
                    throw new Exception("Battle binding");
                Debug.Log("PLAYER PASS battle "+Root.layout);
                Capture(rt,"battle-player");
                var card=CreateWidgetByPrefab<Card>(Root.Q<TemplateContainer>("m_itemRoleInfo").templateSource);
                card.SetData(937);
                if (card.Value!=937) throw new Exception("Card");
                card.Destroy();
                Debug.Log("PLAYER PASS generic widget");
                for(int i=0;i<4;i++)
                {
                    var login=await ui.ShowUIAsyncAwait<LoginUI>();
                    if(login==null || login.Root.Q<Button>("m_btnLogin")==null) throw new Exception("Login");
                    ui.HideUI<LoginUI>();
                    ui.ShowUI(typeof(LoginUI));
                    for(int j=0;j<5;j++) await UniTask.NextFrame();
                    if(i==0) Capture(rt,"login-player");
                    ui.CloseUI<LoginUI>();
                    if(!login.IsDestroyed) throw new Exception("Close");
                }
                Debug.Log("PLAYER PASS login cycles");
                await ui.ShowUIAsyncAwait<TestUI>();
                ui.CloseUI<TestUI>();
                ui.ShowUI<LogUI>("stack");
                ui.CloseUI<LogUI>();
                panel.targetTexture=null;
                UnityEngine.Object.Destroy(rt);
                ui.CloseAll();
                Debug.Log("PLAYER PASS all");
                Application.Quit(0);
            }
            catch(Exception ex)
            {
                Debug.LogError("PLAYER FAIL "+ex);
                Application.Quit(1);
            }
        }
        static void Capture(RenderTexture target,string name)
        {
            var old=RenderTexture.active;
            RenderTexture.active=target;
            var texture=new Texture2D(target.width,target.height,TextureFormat.RGBA32,false);
            texture.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
            texture.Apply();
            File.WriteAllBytes(Path.Combine(Application.dataPath,"..",name+".png"),texture.EncodeToPNG());
            RenderTexture.active=old;
            UnityEngine.Object.Destroy(texture);
        }
    }
}
#endif
