using System.Reflection;
using Godot.Bridge;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using SilksongMod.Characters;
using SilksongMod.Patches;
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
            .Apply();

        var patcher = RitsuLibFramework.CreatePatcher(ModId, "CardVisualPatches");
        patcher.RegisterPatch<HornetCardRenderPatch>();
        patcher.RegisterPatch<HornetCardPortraitPatch>();
        patcher.RegisterPatch<HornetCardEnergyPrefixPatch>();
        patcher.PatchAll();

        Log.Info("[SilksongMod] 模组加载成功！");
    }
}
