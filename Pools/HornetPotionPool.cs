using System.Collections.Generic;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.PotionPools;

namespace SilksongMod.Pools;

/// <summary>
/// 新「大黄蜂（Hornet）」专属药水池占位：暂未制作正式药水，先复用原版铁甲战士药水池内容与视觉资源；
/// 独立于小黄蜂药水池（LittleHornetPotionPool）。
/// </summary>
public sealed class HornetPotionPool : PotionPoolModel
{
    public override string EnergyColorName => "ironclad";

    public override Color LabOutlineColor => StsColors.red;

    protected override IEnumerable<PotionModel> GenerateAllPotions()
    {
        return ModelDb.PotionPool<IroncladPotionPool>().AllPotions.ToList();
    }
}
