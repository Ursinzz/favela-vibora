using System;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace FavelaVibora
{
    [BepInPlugin("com.ursinz.favelavibora", "Favela Vibora - Modo Historia", "1.0.0")]
    [BepInProcess("Among Us.exe")]
    public class Plugin : BasePlugin
    {
        public static ManualLogSource Logger;

        public override void Load()
        {
            Logger = Log;
            ClassInjector.RegisterTypeInIl2Cpp<StoryRunner>();
            AddComponent<StoryRunner>();
            Logger.LogInfo("Favela Vibora carregado! Pratica -> Mira HQ abre o modo historia.");
        }
    }

    // Componente leve: só repassa Update/OnGUI para a classe Story.
    public class StoryRunner : MonoBehaviour
    {
        public StoryRunner(IntPtr ptr) : base(ptr) { }

        void Update()
        {
            try { Story.Tick(); }
            catch (Exception e) { Story.Err(e); }
        }

        void OnGUI()
        {
            try { Story.Gui(); }
            catch (Exception e) { Story.Err(e); }
        }
    }
}
