using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂红色工具【陷阱设置器】衍生的本回合陷阱（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 叠加的陷阱张数；内部 Data 记录累计单次伤害（多张叠加累加）；
/// - 玩家回合结束时（<see cref="AfterSideTurnEnd"/>，<c>side == CombatSide.Player</c>，敌方出手前）：
///   先取出层数与累计伤害并移除本 Power，随后对当前意图攻击的存活敌人
///   （<c>enemy.Monster != null &amp;&amp; enemy.Monster.IntendsToAttack</c>）各造成累计伤害
///   （<see cref="ValueProp.Unpowered"/>，不吃力量、正常与格挡结算），播放 tool_snare_burst.ogg 与陷阱爆裂表现。
/// </summary>
public sealed class HornetSnarePower : ModPowerTemplate
{
    private sealed class Data
    {
        /// <summary>全部叠加陷阱合计的单次伤害。</summary>
        public decimal TotalDamage;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetSnarePowerIcon(),
            SilksongAssetPaths.VanillaHornetSnarePowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetSnarePowerIcon(),
            SilksongAssetPaths.VanillaHornetSnarePowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>当前全部叠加陷阱合计的单次伤害（规范实例无内部数据时返回 0）。</summary>
    public decimal TotalDamage => base.IsMutable ? GetInternalData<Data>().TotalDamage : 0m;

    /// <summary>动态描述：战斗内显示累计伤害（{Damage}）与层数；规范模板预览返回通用规则文案。</summary>
    public override LocString Description
    {
        get
        {
            if (!base.IsMutable)
            {
                return new LocString("powers", base.Id.Entry + ".preview");
            }

            LocString description = new("powers", base.Id.Entry + ".description");
            description.Add("Damage", (int)TotalDamage);
            return description;
        }
    }

    public void AddDamage(decimal amount)
    {
        if (amount <= 0m)
        {
            return;
        }

        GetInternalData<Data>().TotalDamage += amount;
    }

    /// <summary>施加 1 层陷阱并累加伤害；返回是否成功施加。</summary>
    public static async Task<bool> ApplySnareAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        decimal snareDamage,
        Creature? applier,
        CardModel? cardSource)
    {
        if (target == null || target.IsDead || !target.CanReceivePowers)
        {
            return false;
        }

        HornetSnarePower? power = await PowerCmd.Apply<HornetSnarePower>(
            choiceContext,
            target,
            1m,
            applier,
            cardSource);
        if (power == null)
        {
            return false;
        }

        power.AddDamage(snareDamage);
        return true;
    }

    /// <summary>玩家回合结束时对所有意图攻击的存活敌人结算累计伤害，随后移除（先移除防重入）。</summary>
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player)
        {
            return;
        }

        Creature? owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        decimal totalDamage = TotalDamage;
        await PowerCmd.Remove(this);

        if (totalDamage <= 0m || owner.IsDead)
        {
            return;
        }

        ICombatState? combatState = owner.CombatState;
        IReadOnlyList<Creature>? enemies = combatState?.HittableEnemies;
        if (enemies == null)
        {
            return;
        }

        List<Creature> attackingEnemies = [];
        foreach (Creature enemy in enemies)
        {
            if (enemy != null && !enemy.IsDead && enemy.Monster != null && enemy.Monster.IntendsToAttack)
            {
                attackingEnemies.Add(enemy);
            }
        }

        if (attackingEnemies.Count == 0)
        {
            return;
        }

        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolSnareBurstSfx);
        foreach (Creature enemy in attackingEnemies)
        {
            if (enemy.IsDead)
            {
                continue;
            }

            Vector2? center = HornetCombatVfx.GetCreatureCenter(enemy);
            if (center.HasValue)
            {
                // 符文爆裂：snare_loop（14 FPS）在敌人处爆开并叠加短促闪光。
                HornetCombatVfx.PlayToolSnareEffect(center.Value, scale: 0.85f, loops: 1);
                HornetCombatVfx.PlayToolHitSpark(center.Value, scale: 0.9f);
            }

            await CreatureCmd.Damage(
                choiceContext,
                enemy,
                totalDamage,
                ValueProp.Unpowered,
                owner,
                null,
                null);
            await HornetPollipPouchPower.TryApplyFromSourceAsync(choiceContext, owner, enemy, cardSource: null);
        }
    }
}
