namespace GTA
{
    /// <summary>
    /// Minimal stand-in for SHVDN's <c>GTA.WeaponGroup</c> so the pure-C# threat evaluator can be
    /// compiled into the test project without a reference to the ScriptHookVDotNet assembly.
    /// Values mirror ScriptHookVDotNetEnhanced (scripting_v3) exactly.
    /// </summary>
    public enum WeaponGroup : uint
    {
        Unarmed = 2685387236u,
        Melee = 3566412244u,
        Pistol = 416676503u,
        SMG = 3337201093u,
        AssaultRifle = 970310034u,
        DigiScanner = 3539449195u,
        FireExtinguisher = 4257178988u,
        MG = 1159398588u,
        NightVision = 3493187224u,
        Parachute = 431593103u,
        Shotgun = 860033945u,
        Sniper = 3082541095u,
        Stungun = 690389602u,
        Heavy = 2725924767u,
        Thrown = 1548507267u,
        PetrolCan = 1595662460u
    }
}
