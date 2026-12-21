namespace SilksongMod.Mechanics;

/// <summary>
/// 标记接口：大黄蜂初始牌（攻击 / 冲刺 / 跳跃 / 下劈 / 缚丝 / 蓄力攻击）及其临时形态（冲刺攻击）。
/// 统一用于初始遗物的强制回手、留手与满手牌挤出规则，方便后续扩展新的初始牌/衍生形态。
/// </summary>
public interface ILittleHornetInitialCard
{
}

/// <summary>
/// 预留标记接口：后续纹章插槽【佩戴】卡牌（同样享受强制回手/留手占格、不会被满手牌挤出规则移走）。
/// 当前阶段暂无实现类。
/// </summary>
public interface ILittleHornetWornCard
{
}

/// <summary>
/// 标记接口：打出后会让大黄蜂进入空中状态的卡牌（如跳跃、猎手纹章下的冲刺攻击）。
/// 在空中状态打出此类牌时不会触发「非【滞空】牌落地」规则。
/// </summary>
public interface ILittleHornetAirborneSource
{
}
