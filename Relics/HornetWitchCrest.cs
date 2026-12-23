using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 女巫纹章（第 8 大纹章，事件 E2 净化交付获取，<see cref="RelicRarity.Event"/>，不进常规遗物池）：
/// - 槽位：白 1（开 1/锁 0）｜红 2（开 1/锁 1）｜蓝 3（开 1/锁 2）｜黄 0；
/// - 常驻被动（仅本纹章激活时生效）：在 <see cref="AfterCardPlayed"/> 中，每当持有者打出带【织针】词条的攻击牌
///   （<c>card.Type == CardType.Attack &amp;&amp; SilkKeywords.IsHornetNeedle(card)</c>），
///   遍历 <c>CombatState.HittableEnemies</c>，对全体存活敌人各施加 1 层 <see cref="HornetTwistedRootsPower"/>；
/// - 专属牌：`[女巫]攻击` / `[女巫]缚丝` / `[女巫]蓄力斩`。
/// </summary>
public sealed class HornetWitchCrest : HornetCrestRelic
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_witch_crest";
    private const decimal PassiveRootsPerEnemy = 1m;

    public override RelicRarity Rarity => RelicRarity.Event;

    public override int WhiteSlotTotal => 1;

    public override int RedSlotTotal => 2;

    public override int BlueSlotTotal => 3;

    public override int YellowSlotTotal => 0;

    public override int DefaultUnlockedWhite => 1;

    public override int DefaultUnlockedRed => 1;

    public override int DefaultUnlockedBlue => 1;

    public override int DefaultUnlockedYellow => 0;

    public override Type AttackCardType => typeof(HornetWitchAttack);

    public override Type BindCardType => typeof(HornetWitchBind);

    public override Type? ChargeAttackCardType => typeof(HornetWitchChargeSlash);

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

    /// <summary>
    /// 常驻被动：女巫纹章激活时，每打出 1 张【织针】攻击牌，对全体存活敌人各施加 1 层【扭曲根须】。
    /// </summary>
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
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

        ICombatState? combatState = base.Owner.Creature?.CombatState;
        if (combatState == null)
        {
            return;
        }

        IReadOnlyList<Creature> enemies = combatState.HittableEnemies;
        if (enemies == null)
        {
            return;
        }

        foreach (Creature enemy in enemies)
        {
            if (enemy == null || enemy.IsDead || !enemy.CanReceivePowers)
            {
                continue;
            }

            await PowerCmd.Apply<HornetTwistedRootsPower>(
                choiceContext,
                enemy,
                PassiveRootsPerEnemy,
                base.Owner.Creature,
                card);
        }
    }
}
