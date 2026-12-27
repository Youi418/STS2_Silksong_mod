using System;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 收割者纹章（织巢礼拜堂三选一获取，<see cref="RelicRarity.Event"/>，不进常规遗物池）：
/// - 槽位：白 1（开 1/锁 0）｜红 2（开 1/锁 1）｜蓝 2（开 1/锁 1）｜黄 2（开 1/锁 1）；
/// - 专属牌：`[收割者]攻击`（单体 6(9) + 40% 相邻溅射）/ `[收割者]缚丝`（3 层缚丝增益）/ `[收割者]蓄力斩`；
/// - 常驻被动【灵魂收割】：仅当前激活纹章为本纹章时生效，跨回合累计打出的【织针】攻击牌
///   （含重放）次数，每满 3 次往手牌置入 1 张 0 费消耗虚无【灵丝球】（战斗起止清零），
///   战斗内通过遗物角标实时显示 0/1/2 进度。
/// </summary>
public sealed class HornetReaperCrest : HornetCrestRelic
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_reaper_crest";
    private const int NeedleAttacksPerOrb = 3;

    private int _soulHarvestCounter;

    public override RelicRarity Rarity => RelicRarity.Event;

    public override bool ShowCounter =>
        base.IsMutable
        && CombatManager.Instance.IsInProgress
        && ReferenceEquals(HornetCrestRules.GetActiveCrest(base.Owner), this);

    public override int DisplayAmount => _soulHarvestCounter;

    public override int WhiteSlotTotal => 1;

    public override int RedSlotTotal => 2;

    public override int BlueSlotTotal => 2;

    public override int YellowSlotTotal => 2;

    public override int DefaultUnlockedWhite => 1;

    public override int DefaultUnlockedRed => 1;

    public override int DefaultUnlockedBlue => 1;

    public override int DefaultUnlockedYellow => 1;

    public override Type AttackCardType => typeof(HornetReaperAttack);

    public override Type BindCardType => typeof(HornetReaperBind);

    public override Type? ChargeAttackCardType => typeof(HornetReaperChargeSlash);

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

    /// <summary>
    /// 常驻被动【灵魂收割】：每打出 1 张带【织针】词条的攻击牌（含重放）计数 +1，
    /// 每满 3 次清零并往手牌置入 1 张【灵丝球】；仅本纹章为当前激活纹章时生效。
    /// </summary>
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await base.AfterCardPlayed(choiceContext, cardPlay);

        if (base.Owner == null
            || cardPlay?.Card == null
            || cardPlay.Player != base.Owner
            || !ReferenceEquals(HornetCrestRules.GetActiveCrest(base.Owner), this))
        {
            return;
        }

        CardModel card = cardPlay.Card;
        if (card.Type != CardType.Attack || !SilkKeywords.IsHornetNeedle(card))
        {
            return;
        }

        _soulHarvestCounter++;
        bool spawnOrb = _soulHarvestCounter >= NeedleAttacksPerOrb;
        if (spawnOrb)
        {
            _soulHarvestCounter = 0;
        }

        InvokeDisplayAmountChanged();

        if (spawnOrb)
        {
            await HornetReaperBindPower.AddSilkOrbToHandAsync(base.Owner);
        }
    }

    /// <summary>战斗开始：清零灵魂收割进度。</summary>
    public override async Task BeforeCombatStart()
    {
        _soulHarvestCounter = 0;
        InvokeDisplayAmountChanged();
        await base.BeforeCombatStart();
    }

    /// <summary>战斗结束：清零灵魂收割进度。</summary>
    public override async Task AfterCombatEnd(CombatRoom room)
    {
        _soulHarvestCounter = 0;
        InvokeDisplayAmountChanged();
        await base.AfterCombatEnd(room);
    }
}
