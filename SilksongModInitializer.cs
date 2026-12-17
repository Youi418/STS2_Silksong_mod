using System.Reflection;
using Godot.Bridge;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;

namespace SilksongMod;

[ModInitializer(nameof(Initialize))]
public static class SilksongModInitializer
{
    public static void Initialize()
    {
        ScriptManagerBridge.LookupScriptsInAssembly(Assembly.GetExecutingAssembly());
        Log.Info("[SilksongMod] 模组加载成功！");
    }
}
