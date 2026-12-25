using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace SilksongMod.Pools;

/// <summary>
/// 新「大黄蜂（Hornet）」专属遗物池（独立于小黄蜂遗物池与铁甲战士原版遗物池）：
/// 不再复用铁甲战士遗物池占位；原有遗物与本单新增专属遗物通过 RitsuLib
/// <c>CreateContentPack.Relic&lt;HornetRelicPool, ...&gt;()</c> 注册（由 <c>ModHelper.ConcatModelsFromMods</c> 并入池中）。
/// 池内 <see cref="MegaCrit.Sts2.Core.Entities.Relics.RelicRarity.Event"/> / <c>Starter</c> 稀有度遗物
/// 不参与常规/商店/Boss 随机抽取，仅 <c>Common</c>/<c>Uncommon</c>/<c>Rare</c>/<c>Shop</c>/<c>Boss</c> 进入对应随机池。
/// </summary>
public sealed class HornetRelicPool : RelicPoolModel
{
    public override string EnergyColorName => "ironclad";

    public override Color LabOutlineColor => StsColors.red;

    protected override IEnumerable<RelicModel> GenerateAllRelics()
    {
        return Array.Empty<RelicModel>();
    }
}
