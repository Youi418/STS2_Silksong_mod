using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;

namespace SilksongMod.Pools;

/// <summary>
/// 大黄蜂专属卡池占位：暂未制作正式卡牌，先复用原版铁甲战士卡池内容与视觉资源。
/// </summary>
public sealed class HornetCardPool : CardPoolModel
{
    public override string Title => "ironclad";

    public override string EnergyColorName => "ironclad";

    public override string CardFrameMaterialPath => "card_frame_red";

    public override Color DeckEntryCardColor => new Color("D62000");

    public override Color EnergyOutlineColor => new Color("802020");

    public override bool IsColorless => false;

    protected override CardModel[] GenerateAllCards()
    {
        return ModelDb.CardPool<IroncladCardPool>().AllCards.ToArray();
    }
}
