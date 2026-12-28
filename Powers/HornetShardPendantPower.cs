using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂黄色工具【碎壳挂坠】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// 本回合有效，我方回合结束时（<see cref="AfterSideTurnEnd"/>）自动移除；
/// 内部 Data 记录本回合每次触发的灵丝与升级额外格挡，同回合多次打出可叠加。
/// </summary>
public sealed class HornetShardPendantPower : ModPowerTemplate
{
    private sealed class Data
    {
        /// <summary>本回合每打出 1 张红色工具获得的灵丝（每张碎壳挂坠 +1）。</summary>
        public int SilkPerRedTool;

        /// <summary>本回合每打出 1 张红色工具额外获得的格挡（升级版每张 +2）。</summary>
        public int BlockPerRedTool;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetShardPendantPowerIcon(),
            SilksongAssetPaths.VanillaHornetShardPendantPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetShardPendantPowerIcon(),
            SilksongAssetPaths.VanillaHornetShardPendantPowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    private int DisplaySilk => base.IsMutable ? GetInternalData<Data>().SilkPerRedTool : 1;

    private int DisplayBlock => base.IsMutable ? GetInternalData<Data>().BlockPerRedTool : 0;

    public override LocString Description
    {
        get
        {
            if (!base.IsMutable || base.Owner == null)
            {
                return new LocString("powers", base.Id.Entry + ".preview");
            }

            LocString description = new(
                "powers",
                base.Id.Entry + (DisplayBlock > 0 ? ".description_upgraded" : ".description"));
            description.Add("Silk", DisplaySilk);
            description.Add("Block", DisplayBlock);
            return description;
        }
    }

    /// <summary>施加/叠加 1 张碎壳挂坠的本回合效果（升级版同时追加每张红工具 +2 格挡）。</summary>
    public static async Task ApplyShardPendantAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        bool upgraded,
        CardModel? cardSource)
    {
        if (target == null || target.IsDead || !target.CanReceivePowers)
        {
            return;
        }

        HornetShardPendantPower? power = await PowerCmd.Apply<HornetShardPendantPower>(
            choiceContext,
            target,
            1m,
            target,
            cardSource);
        if (power == null)
        {
            return;
        }

        Data data = power.GetInternalData<Data>();
        data.SilkPerRedTool += 1;
        if (upgraded)
        {
            data.BlockPerRedTool += 2;
        }
    }

    /// <summary>本回合每打出 1 张红色工具（含重放）触发一次灵丝与升级额外格挡。</summary>
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Creature? owner = base.Owner;
        if (owner == null
            || owner.IsDead
            || Amount <= 0
            || owner.Player == null
            || cardPlay?.Card is not HornetRedToolCard
            || cardPlay.Player != owner.Player)
        {
            return;
        }

        Data data = GetInternalData<Data>();
        Player player = owner.Player;
        if (data.SilkPerRedTool > 0)
        {
            await SilkResource.GainSilk(player, data.SilkPerRedTool, cardPlay.Card);
        }

        if (data.BlockPerRedTool > 0 && !owner.IsDead)
        {
            await CreatureCmd.GainBlock(owner, data.BlockPerRedTool, ValueProp.Unpowered, null);
        }
    }

    /// <summary>我方回合结束时自动移除本 Power（仅本回合有效）。</summary>
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Player)
        {
            await PowerCmd.Remove(this);
        }
    }
}
