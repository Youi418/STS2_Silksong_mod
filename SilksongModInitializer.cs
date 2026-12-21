using System.Reflection;
using Godot.Bridge;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using SilksongMod.Cards;
using SilksongMod.Characters;
using SilksongMod.Patches;
using SilksongMod.Pools;
using SilksongMod.Relics;
using STS2RitsuLib;
using STS2RitsuLib.Patching.Core;

namespace SilksongMod;

[ModInitializer(nameof(Initialize))]
public static class SilksongModInitializer
{
    public const string ModId = "silksong_mod";

    public static void Initialize()
    {
        ScriptManagerBridge.LookupScriptsInAssembly(Assembly.GetExecutingAssembly());

        RitsuLibFramework.CreateContentPack(ModId)
            .Character<Hornet>()
            .Card<HornetCardPool, HornetStrike>()
            .Card<HornetCardPool, HornetDefend>()
            .Card<HornetCardPool, HornetBash>()
            .Card<HornetCardPool, HornetSting>()
            .Card<HornetCardPool, HornetWeave>()
            .Card<HornetCardPool, HornetFocus>()
            .Card<HornetCardPool, HornetLance>()
            .Relic<HornetRelicPool, HornetStarterRelic>()
            .Relic<HornetRelicPool, HunterCrest>()
            .Apply();

        var patcher = RitsuLibFramework.CreatePatcher(ModId, "CardVisualPatches");
        patcher.RegisterPatch<HornetCardRenderPatch>();
        patcher.RegisterPatch<HornetCardPortraitPatch>();
        patcher.RegisterPatch<HornetCardPoolResetPatch>();
        patcher.RegisterPatch<HornetEnergyIconPathPatch>();
        patcher.PatchAll();

        var audioPatcher = RitsuLibFramework.CreatePatcher(ModId, "HornetSelectAudioPatches");
        audioPatcher.RegisterPatch<HornetCharacterSelectAudioPatch>();
        audioPatcher.RegisterPatch<HornetCharacterSelectClosedPatch>();
        audioPatcher.RegisterPatch<HornetCharacterSelectBeginRunPatch>();
        audioPatcher.RegisterPatch<HornetSelectSfxInterceptPatch>();
        audioPatcher.PatchAll();

        Log.Info("[SilksongMod] 模组加载成功！");
    }
}
