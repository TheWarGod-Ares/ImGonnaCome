using BepInEx;
using BlackMagicAPI.Managers;

namespace ImGonnaCome
{
    [BepInPlugin(Plugin.GUID, Plugin.NAME, Plugin.VERSION)]
    [BepInDependency("com.d1gq.black.magic.api")]
    public class Plugin : BaseUnityPlugin
    {
        public const string GUID    = "com.thewargod_ares.imgonnacome";
        public const string NAME    = "ImGonnaCome";
        public const string VERSION = "1.0.0";

        private void Awake()
        {
            BlackMagicManager.RegisterSpell(this, typeof(ImGonnaComeData), typeof(ImGonnaComeLogic));
            Logger.LogInfo("[ImGonnaCome] Loaded.");
        }
    }
}
