using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 大黄蜂专属遗物【熔岩钟】（<see cref="RelicRarity.Rare"/>，进入 HornetRelicPool 稀有池）：
/// - 免疫战斗外伤害：重写 <see cref="ModifyDamageMultiplicative"/>：当持有者非战斗内
///   （<c>!CombatManager.Instance.IsInProgress</c>）且 <c>target == Owner.Creature</c> 时，<c>Flash()</c> 并返回 <c>0m</c>
///   （反编译核实 <c>CreatureCmd.Damage</c> 在战斗外同样调用 <c>Hook.ModifyDamage</c>）；
/// - 免疫扣除最大生命值：反编译核实 <c>CreatureCmd.LoseMaxHp</c> 不经过任何 Hook，
///   故在 <see cref="Patches.HornetMagmaBellPreventLoseMaxHpPatch"/> 中以 Harmony Prefix 拦截并 <c>Flash()</c>。
/// </summary>
public sealed class HornetMagmaBellRelic : ModRelicTemplate
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_magma_bell";

    public override RelicRarity Rarity => RelicRarity.Rare;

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

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (!base.IsMutable || base.IsMelted)
        {
            return 1m;
        }

        Player? owner = base.Owner;
        if (owner?.Creature != null
            && ReferenceEquals(target, owner.Creature)
            && !CombatManager.Instance.IsInProgress)
        {
            Flash();
            return 0m;
        }

        return 1m;
    }
}
