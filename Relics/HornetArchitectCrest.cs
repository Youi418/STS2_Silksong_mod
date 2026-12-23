using System;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 建筑师纹章（第 2 层「建筑师教堂」事件免费获取，<see cref="RelicRarity.Event"/>，不再进入 Boss 随机掉落池）：
/// - 槽位：白 0｜红 3（开 3/锁 0）｜蓝 2（开 0/锁 2）｜黄 2（开 0/锁 2）；
/// - 常驻被动（仅本纹章激活时生效）：
///   1. 获得金币 ×1.3：覆写 <see cref="ModifyGoldGained"/>（与原版 BowlerHat 同一入口，
///      <c>PlayerCmd.GainGold</c> 最终以 <c>(int)amount</c> 截断入账）；
///   2. 打出织入建筑师红槽的红工具时，以确定性 RNG <c>RunState.Rng.CombatCardSelection</c> 判定 30% 返还其实际支付能量；
/// - 专属牌：`[建筑师]攻击` / `[建筑师]缚丝` / `[建筑师]蓄力斩`。
/// </summary>
public sealed class HornetArchitectCrest : HornetCrestRelic
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_architect_crest";
    private const decimal GoldGainMultiplier = 1.3m;
    private const float EnergyRefundChance = 0.30f;

    public override RelicRarity Rarity => RelicRarity.Event;

    public override int WhiteSlotTotal => 0;

    public override int RedSlotTotal => 3;

    public override int BlueSlotTotal => 2;

    public override int YellowSlotTotal => 2;

    public override int DefaultUnlockedWhite => 0;

    public override int DefaultUnlockedRed => 3;

    public override int DefaultUnlockedBlue => 0;

    public override int DefaultUnlockedYellow => 0;

    public override Type AttackCardType => typeof(HornetArchitectAttack);

    public override Type BindCardType => typeof(HornetArchitectBind);

    public override Type? ChargeAttackCardType => typeof(HornetArchitectChargeSlash);

    public override RelicAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicTexture(AssetFileStem),
            SilksongAssetPaths.VanillaRelicIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicOutlineTexture(AssetFileStem),
            SilksongAssetPaths.VanillaRelicIconOutlinePlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicTexture(AssetFileStem),
            SilksongAssetPaths.VanillaRelicBigIconPlaceholder));

    public override Task AfterObtained()
    {
        HornetCrestRules.SyncPlayerCrestState(base.Owner);
        return Task.CompletedTask;
    }

    /// <summary>常驻被动 1：建筑师纹章激活时，获得金币 ×1.3。</summary>
    public override decimal ModifyGoldGained(Player player, decimal amount)
    {
        if (base.Owner == null
            || player != base.Owner
            || !ReferenceEquals(HornetCrestRules.GetActiveCrest(base.Owner), this))
        {
            return amount;
        }

        return amount * GoldGainMultiplier;
    }

    /// <summary>
    /// 常驻被动 2：打出织入建筑师红槽的红工具牌时，30% 概率返还该牌实际支付的能量。
    /// 使用游戏确定性 RNG（RunState.Rng.CombatCardSelection，多人同步安全），不使用任何非确定性随机数。
    /// </summary>
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null
            || cardPlay == null
            || cardPlay.Player != base.Owner
            || !ReferenceEquals(HornetCrestRules.GetActiveCrest(base.Owner), this))
        {
            return;
        }

        CardModel? card = cardPlay.Card;
        if (card == null
            || !card.IsMutable
            || card.Owner != base.Owner
            || !HornetCrestRules.IsCardWovenInColor(base.Owner, card, HornetSlotColor.Red))
        {
            return;
        }

        int energySpent = cardPlay.Resources.EnergySpent;
        if (energySpent <= 0)
        {
            return;
        }

        if (base.Owner.RunState.Rng.CombatCardSelection.NextFloat() < EnergyRefundChance)
        {
            await PlayerCmd.GainEnergy(energySpent, base.Owner);
        }
    }
}
