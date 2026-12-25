using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace SilksongMod.Pools;

/// <summary>
/// 新「大黄蜂（Hornet）」专属药水池（独立于小黄蜂药水池与铁甲战士原版药水池）：
/// 不再复用铁甲战士药水池占位；4 瓶正式专属药水通过 RitsuLib
/// <c>CreateContentPack.Potion&lt;HornetPotionPool, ...&gt;()</c> 注册（由 <c>ModHelper.ConcatModelsFromMods</c> 并入池中）。
/// </summary>
public sealed class HornetPotionPool : PotionPoolModel
{
    public override string EnergyColorName => "ironclad";

    public override Color LabOutlineColor => StsColors.red;

    protected override IEnumerable<PotionModel> GenerateAllPotions()
    {
        return Array.Empty<PotionModel>();
    }
}
