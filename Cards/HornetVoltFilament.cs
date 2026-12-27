using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using SilksongMod.Mechanics;
using SilksongMod.Powers;

namespace SilksongMod.Cards;

/// <summary>
/// 蓝色工具「伏特丝」（Volt Filament）：稀有，2(1) 费，能力，自身。
/// 获得 <see cref="HornetVoltFilamentPower"/>：所有灵丝技能伤害 +25%（与萨满纹章 +40% 加法叠加为 ×1.65），
/// 灵丝技能按固定次数追加 5 点伤害并触发原版紫电雷纹特效与音效。
/// 本牌 ModelId 为 <c>SILKSONG_MOD_CARD_HORNET_VOLT_FILAMENT</c>，自动激活【电枢球】蓝槽联动。
/// </summary>
public sealed class HornetVoltFilament : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_volt_filament";

    public HornetVoltFilament()
        : base(2, CardType.Power, CardRarity.Rare, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.FromPower<HornetVoltFilamentPower>(),
            HoverTipFactory.FromPower<HornetParryPower>());

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await PowerCmd.Apply<HornetVoltFilamentPower>(
            choiceContext,
            base.Owner.Creature,
            1m,
            base.Owner.Creature,
            this);
    }

    protected override void OnUpgrade()
    {
        base.EnergyCost.UpgradeBy(-1);
    }
}
