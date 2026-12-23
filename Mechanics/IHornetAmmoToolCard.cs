namespace SilksongMod.Mechanics;

/// <summary>
/// 【弹药工具牌】轻量预留接口（Phase 3 红色工具实现本接口即可与建筑师缚丝零耦合联动）：
/// - <see cref="CurrentAmmo"/> / <see cref="MaxAmmo"/>：当前弹药与上限；
/// - <see cref="NeedsReload"/>：当前弹药是否未满（需要补弹）；
/// - <see cref="RefillAmmoFull"/>：将弹药回满至 <see cref="MaxAmmo"/>。
/// </summary>
public interface IHornetAmmoToolCard
{
    int CurrentAmmo { get; }

    int MaxAmmo { get; }

    bool NeedsReload => CurrentAmmo < MaxAmmo;

    void RefillAmmoFull();
}
