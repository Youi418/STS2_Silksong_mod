using System.Collections.Generic;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.RelicPools;

namespace SilksongMod.Pools;

/// <summary>
/// 大黄蜂专属遗物池占位：暂未制作正式遗物，先复用原版铁甲战士遗物池内容与视觉资源。
/// </summary>
public sealed class LittleHornetRelicPool : RelicPoolModel
{
    public override string EnergyColorName => "ironclad";

    public override Color LabOutlineColor => StsColors.red;

    protected override IEnumerable<RelicModel> GenerateAllRelics()
    {
        return ModelDb.RelicPool<IroncladRelicPool>().AllRelics.ToList();
    }
}
