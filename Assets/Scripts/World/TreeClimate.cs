using UnityEngine;

/// <summary>
/// Where trees can grow (2026-12-19, the user: the oxygen should have to rise before trees grow outside the oxygen
/// machines' circles, so insect machines and the early game stay tied to the circles). Inside an
/// <see cref="OxygenZone"/> trees always grow; outside one the planet's oxygen must have reached
/// <see cref="OutsideOxygen"/> (the console's "Çok ince / Very thin" level, the same as wild trees need).
/// Used by tree saplings (placing and growing) and the trees of green regions (<see cref="RegionGreenery"/>).
/// </summary>
public static class TreeClimate
{
    public const float OutsideOxygen = 60f;

    public static bool OxygenOk => PlanetSystem.Instance == null || PlanetSystem.Instance.Get(PlanetStat.Oxygen) >= OutsideOxygen;

    public static bool CanGrowAt(Vector3 p) => OxygenOk || OxygenZone.Covers(p);
}
