using System;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【裂痕面具】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 面具层数（每次抵挡消耗 1 层；多张叠加并保留最高回复灵丝量）；
/// - 内部 Data 记录触发时回复的灵丝量 <c>SilkGain</c>（普通 6 / 升级 9，多张叠加取较高值）；
/// - 反编译核实（参考原版 <c>BufferPower</c> / <c>IntangiblePower</c>）：
///   ① <see cref="ModifyHpLostAfterOstyLate"/>：在穿盾后、其它减伤之后检查本次待扣生命
///      <c>amount &gt;= Owner.CurrentHp</c>（致死）且 <c>amount &gt; 0</c> 时返回 0（将致死伤害降为 0 伤）；
///      该钩子亦用于伤害预览，保持纯函数无副作用；
///   ② <see cref="AfterModifyingHpLostAfterOsty"/>：仅在实际生效的伤害结算阶段被引擎回调（且本 Power 确实修改了数值），
///      此时消耗 1 层（归零由 <c>PowerCmd.Decrement</c> 自动移除）并立刻通过
///      <see cref="SilkResource.GainSilk"/> 回复 <c>SilkGain</c> 点灵丝。
/// </summary>
public sealed class HornetFracturedMaskPower : ModPowerTemplate
{
    public const int DefaultSilkGain = 6;

    private sealed class Data
    {
        /// <summary>触发时回复的灵丝量（多张叠加取最高值）。</summary>
        public int SilkGain = DefaultSilkGain;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetFracturedMaskPowerIcon(),
            SilksongAssetPaths.VanillaHornetFracturedMaskPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetFracturedMaskPowerIcon(),
            SilksongAssetPaths.VanillaHornetFracturedMaskPowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>触发时回复的灵丝量（规范实例返回默认 6）。</summary>
    public int SilkGain => base.IsMutable ? GetInternalData<Data>().SilkGain : DefaultSilkGain;

    /// <summary>动态描述：显示触发回复的灵丝量（{SilkGain}）与当前层数（{Amount}）。</summary>
    public override LocString Description
    {
        get
        {
            if (!base.IsMutable || base.Owner == null)
            {
                return new LocString("powers", base.Id.Entry + ".preview");
            }

            LocString description = new("powers", base.Id.Entry + ".description");
            description.Add("SilkGain", SilkGain);
            return description;
        }
    }

    /// <summary>
    /// 施加/叠加 1 层【裂痕面具】：层数 +1，回复灵丝量取已有与本次的较高值。
    /// </summary>
    public static async Task ApplyMaskAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        decimal silkGain,
        CardModel? cardSource)
    {
        if (target == null || target.IsDead || silkGain <= 0m)
        {
            return;
        }

        HornetFracturedMaskPower? power = await PowerCmd.Apply<HornetFracturedMaskPower>(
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
        data.SilkGain = Math.Max(data.SilkGain, (int)silkGain);
    }

    /// <summary>
    /// 致死拦截（穿盾后阶段晚于 BufferPower 等常规减伤）：即将承受的穿盾生命损失 &gt;= 当前生命时降为 0。
    /// 仅在战斗伤害结算/伤害预览时被调用，不做任何状态修改。
    /// </summary>
    public override decimal ModifyHpLostAfterOstyLate(
        Creature target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        DamagePreviewTiming timing)
    {
        Creature? owner = base.Owner;
        if (owner == null
            || owner.IsDead
            || Amount <= 0
            || !ReferenceEquals(target, owner)
            || amount <= 0m
            || owner.CurrentHp <= 0)
        {
            return amount;
        }

        return amount >= owner.CurrentHp ? 0m : amount;
    }

    /// <summary>实际伤害结算生效且本 Power 已拦截致死伤害：消耗 1 层并立刻回复灵丝。</summary>
    public override async Task AfterModifyingHpLostAfterOsty()
    {
        Creature? owner = base.Owner;
        if (owner == null || !base.IsMutable)
        {
            return;
        }

        int silkGain = SilkGain;
        Flash();

        if (Amount <= 1)
        {
            await PowerCmd.Remove(this);
        }
        else
        {
            await PowerCmd.Decrement(this);
        }

        Player? player = owner.Player;
        if (player != null && !owner.IsDead)
        {
            await SilkResource.GainSilk(player, silkGain, this);
        }
    }
}
