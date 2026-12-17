using System.Reflection;
using Godot.Bridge;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using SilksongMod.Characters;
using STS2RitsuLib;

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

        Log.Info("[SilksongMod] 模组加载成功！");
    }
}
