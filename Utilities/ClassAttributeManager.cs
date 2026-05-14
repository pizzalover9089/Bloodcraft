using Bloodcraft.Services;
using Bloodcraft.Systems.Leveling;
using ProjectM;
using System.Text.RegularExpressions;
using Unity.Entities;
using VampireCommandFramework;
using static Bloodcraft.Systems.Leveling.ClassManager;

namespace Bloodcraft.Utilities;

internal static class ClassAttributeManager
{
    static EntityManager EntityManager => Core.EntityManager;

    private static readonly Dictionary<PlayerClass, Dictionary<ClassStatType, float>> _classAttributeCache = [];
    private static readonly Dictionary<PlayerClass, List<PrefabGUID>> _classBuffCache = [];
    // Cache para armazenar os valores aplicados anteriormente (para remoção)
    private static readonly Dictionary<Entity, Dictionary<ClassStatType, float>> _appliedAttributeValues = [];

    static ClassAttributeManager()
    {
        InitializeAttributesCache();
        InitializeBuffsCache();
    }

    private static void InitializeAttributesCache()
    {
        _classAttributeCache[PlayerClass.Luciferius] = ParseAttributeString(ConfigService.LuciferiusAttributes);
        _classAttributeCache[PlayerClass.Valentius] = ParseAttributeString(ConfigService.ValentiusAttributes);
        _classAttributeCache[PlayerClass.VampireLord] = ParseAttributeString(ConfigService.VampireLordAttributes);
        _classAttributeCache[PlayerClass.ShadowBlade] = ParseAttributeString(ConfigService.ShadowBladeAttributes);
        _classAttributeCache[PlayerClass.ArcaneSorcerer] = ParseAttributeString(ConfigService.ArcaneSorcererAttributes);
        _classAttributeCache[PlayerClass.DeathMage] = ParseAttributeString(ConfigService.DeathMageAttributes);
    }

    private static void InitializeBuffsCache()
    {
        _classBuffCache[PlayerClass.Luciferius] = ParseBuffString(ConfigService.LuciferiusBuffs);
        _classBuffCache[PlayerClass.Valentius] = ParseBuffString(ConfigService.ValentiusBuffs);
        _classBuffCache[PlayerClass.VampireLord] = ParseBuffString(ConfigService.VampireLordBuffs);
        _classBuffCache[PlayerClass.ShadowBlade] = ParseBuffString(ConfigService.ShadowBladeBuffs);
        _classBuffCache[PlayerClass.ArcaneSorcerer] = ParseBuffString(ConfigService.ArcaneSorcererBuffs);
        _classBuffCache[PlayerClass.DeathMage] = ParseBuffString(ConfigService.DeathMageBuffs);
    }

    private static Dictionary<ClassStatType, float> ParseAttributeString(string attributeString)
    {
        var attributes = new Dictionary<ClassStatType, float>();

        if (string.IsNullOrEmpty(attributeString))
            return attributes;

        try
        {
            // Format: "PhysicalPower:0.15,MaxHealth:0.10"
            var pairs = attributeString.Split(',');
            foreach (var pair in pairs)
            {
                var parts = pair.Trim().Split(':');
                if (parts.Length == 2 && float.TryParse(parts[1], out var value))
                {
                    if (Enum.TryParse<ClassStatType>(parts[0].Trim(), ignoreCase: true, out var statType))
                    {
                        attributes[statType] = value;
                    }
                    else
                    {
                        Core.Log.LogWarning($"Unknown ClassStatType: {parts[0]}");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Core.Log.LogError($"Error parsing class attributes: {ex.Message}");
        }

        return attributes;
    }

    private static List<PrefabGUID> ParseBuffString(string buffString)
    {
        var buffs = new List<PrefabGUID>();

        if (string.IsNullOrEmpty(buffString))
            return buffs;

        try
        {
            // Format: "123456,789012,345678"
            var buffIds = buffString.Split(',');
            foreach (var buffId in buffIds)
            {
                if (int.TryParse(buffId.Trim(), out var id) && id != 0)
                {
                    buffs.Add(new PrefabGUID(id));
                }
            }
        }
        catch (Exception ex)
        {
            Core.Log.LogError($"Error parsing class buffs: {ex.Message}");
        }

        return buffs;
    }

    public static Dictionary<ClassStatType, float> GetClassAttributes(PlayerClass playerClass)
    {
        if (_classAttributeCache.TryGetValue(playerClass, out var attributes))
        {
            return new Dictionary<ClassStatType, float>(attributes);
        }

        return [];
    }

    public static List<PrefabGUID> GetClassBuffs(PlayerClass playerClass)
    {
        if (_classBuffCache.TryGetValue(playerClass, out var buffs))
        {
            return new List<PrefabGUID>(buffs);
        }

        return [];
    }

    public static void ApplyClassAttributes(Entity playerCharacter, PlayerClass playerClass)
    {
        var attributes = GetClassAttributes(playerClass);

        if (attributes.Count == 0)
            return;

        try
        {
            var appliedValues = new Dictionary<ClassStatType, float>();

            foreach (var (statType, percentage) in attributes)
            {
                float appliedValue = ApplyStatModifier(playerCharacter, statType, percentage);
                appliedValues[statType] = appliedValue;
            }

            if (appliedValues.Count > 0)
            {
                _appliedAttributeValues[playerCharacter] = appliedValues;
            }
        }
        catch (Exception ex)
        {
            Core.Log.LogError($"Error applying class attributes for {playerClass}: {ex.Message}");
        }
    }

    public static void ApplyClassBuffs(Entity playerCharacter, PlayerClass playerClass)
    {
        var buffs = GetClassBuffs(playerClass);

        if (buffs.Count == 0)
            return;

        try
        {
            foreach (var buffGuid in buffs)
            {
                Buffs.TryApplyPermanentBuff(playerCharacter, buffGuid);
            }
        }
        catch (Exception ex)
        {
            Core.Log.LogError($"Error applying class buffs for {playerClass}: {ex.Message}");
        }
    }

    public static void RemoveClassAttributes(Entity playerCharacter, PlayerClass playerClass)
    {
        try
        {
            if (_appliedAttributeValues.TryGetValue(playerCharacter, out var appliedValues))
            {
                foreach (var (statType, appliedValue) in appliedValues)
                {
                    RemoveStatModifier(playerCharacter, statType, appliedValue);
                }

                _appliedAttributeValues.Remove(playerCharacter);
            }
        }
        catch (Exception ex)
        {
            Core.Log.LogError($"Error removing class attributes for {playerClass}: {ex.Message}");
        }
    }

    public static void RemoveClassBuffs(Entity playerCharacter, PlayerClass playerClass)
    {
        var buffs = GetClassBuffs(playerClass);

        if (buffs.Count == 0)
            return;

        try
        {
            foreach (var buffGuid in buffs)
            {
                Buffs.TryRemoveBuff(playerCharacter, buffGuid);
            }
        }
        catch (Exception ex)
        {
            Core.Log.LogError($"Error removing class buffs for {playerClass}: {ex.Message}");
        }
    }

    /// <summary>
    /// Aplica um modificador percentual a um atributo.
    /// percentage = 0.15 significa +15% do valor base
    /// Retorna o valor absoluto adicionado
    /// </summary>
    private static float ApplyStatModifier(Entity playerCharacter, ClassStatType statType, float percentage)
    {
        var unitStats = EntityManager.GetComponentData<UnitStats>(playerCharacter);
        float baseValue = GetBaseStatValue(unitStats, statType);
        float increase = baseValue * percentage;

        switch (statType)
        {
            case ClassStatType.PhysicalPower:
                unitStats.PhysicalPower += (int)increase;
                break;
            case ClassStatType.ResourcePower:
                unitStats.ResourcePower += (int)increase;
                break;
            case ClassStatType.SiegePower:
                unitStats.SiegePower += (int)increase;
                break;
            case ClassStatType.ResourceYield:
                unitStats.ResourceYield += increase;
                break;
            case ClassStatType.MaxHealth:
                unitStats.MaxHealth += (int)increase;
                break;
            case ClassStatType.MovementSpeed:
                unitStats.MovementSpeed += increase;
                break;
            case ClassStatType.CooldownRecoveryRate:
                unitStats.SpellCooldownRecoveryRate += increase;
                unitStats.WeaponCooldownRecoveryRate += increase;
                break;
            case ClassStatType.PhysicalResistance:
                unitStats.PhysicalResistance += increase;
                break;
            case ClassStatType.FireResistance:
                unitStats.FireResistance += increase;
                break;
            case ClassStatType.HolyResistance:
                unitStats.HolyResistance += increase;
                break;
            case ClassStatType.SilverResistance:
                unitStats.SilverResistance += increase;
                break;
            case ClassStatType.SunChargeTime:
                unitStats.SunChargeTime += increase;
                break;
            case ClassStatType.SunResistance:
                unitStats.SunResistance += increase;
                break;
            case ClassStatType.GarlicResistance:
                unitStats.GarlicResistance += increase;
                break;
            case ClassStatType.Vision:
                unitStats.Vision += increase;
                break;
            case ClassStatType.SpellResistance:
                unitStats.SpellResistance += increase;
                break;
            case ClassStatType.Radial_SpellResistance:
                unitStats.Radial_SpellResistance += increase;
                break;
            case ClassStatType.SpellPower:
                unitStats.SpellPower += (int)increase;
                break;
            case ClassStatType.PassiveHealthRegen:
                unitStats.PassiveHealthRegen += increase;
                break;
            case ClassStatType.PhysicalLifeLeech:
                unitStats.PhysicalLifeLeech += increase;
                break;
            case ClassStatType.SpellLifeLeech:
                unitStats.SpellLifeLeech += increase;
                break;
            case ClassStatType.PhysicalCriticalStrikeChance:
                unitStats.PhysicalCriticalStrikeChance += increase;
                break;
            case ClassStatType.PhysicalCriticalStrikeDamage:
                unitStats.PhysicalCriticalStrikeDamage += increase;
                break;
            case ClassStatType.SpellCriticalStrikeChance:
                unitStats.SpellCriticalStrikeChance += increase;
                break;
            case ClassStatType.SpellCriticalStrikeDamage:
                unitStats.SpellCriticalStrikeDamage += increase;
                break;
            case ClassStatType.AbilityAttackSpeed:
                unitStats.AbilityAttackSpeed += increase;
                break;
            case ClassStatType.DamageVsUndeads:
                unitStats.DamageVsUndeads += increase;
                break;
            case ClassStatType.DamageVsHumans:
                unitStats.DamageVsHumans += increase;
                break;
            case ClassStatType.DamageVsDemons:
                unitStats.DamageVsDemons += increase;
                break;
            case ClassStatType.DamageVsMechanical:
                unitStats.DamageVsMechanical += increase;
                break;
            case ClassStatType.DamageVsBeasts:
                unitStats.DamageVsBeasts += increase;
                break;
            case ClassStatType.DamageVsCastleObjects:
                unitStats.DamageVsCastleObjects += increase;
                break;
            case ClassStatType.DamageVsVampires:
                unitStats.DamageVsVampires += increase;
                break;
            case ClassStatType.ResistVsUndeads:
                unitStats.ResistVsUndeads += increase;
                break;
            case ClassStatType.ResistVsHumans:
                unitStats.ResistVsHumans += increase;
                break;
            case ClassStatType.ResistVsDemons:
                unitStats.ResistVsDemons += increase;
                break;
            case ClassStatType.ResistVsMechanical:
                unitStats.ResistVsMechanical += increase;
                break;
            case ClassStatType.ResistVsBeasts:
                unitStats.ResistVsBeasts += increase;
                break;
            case ClassStatType.ResistVsCastleObjects:
                unitStats.ResistVsCastleObjects += increase;
                break;
            case ClassStatType.ResistVsVampires:
                unitStats.ResistVsVampires += increase;
                break;
            case ClassStatType.DamageVsWood:
                unitStats.DamageVsWood += increase;
                break;
            case ClassStatType.DamageVsMineral:
                unitStats.DamageVsMineral += increase;
                break;
            case ClassStatType.DamageVsVegetation:
                unitStats.DamageVsVegetation += increase;
                break;
            case ClassStatType.DamageVsLightArmor:
                unitStats.DamageVsLightArmor += increase;
                break;
            case ClassStatType.DamageVsVBloods:
                unitStats.DamageVsVBloods += increase;
                break;
            case ClassStatType.DamageVsMagic:
                unitStats.DamageVsMagic += increase;
                break;
            case ClassStatType.ReducedResourceDurabilityLoss:
                unitStats.ReducedResourceDurabilityLoss += increase;
                break;
            case ClassStatType.PrimaryAttackSpeed:
                unitStats.PrimaryAttackSpeed += increase;
                break;
            case ClassStatType.ImmuneToHazards:
                unitStats.ImmuneToHazards += increase;
                break;
            case ClassStatType.PrimaryLifeLeech:
                unitStats.PrimaryLifeLeech += increase;
                break;
            case ClassStatType.HealthRecovery:
                unitStats.HealthRecovery += (int)increase;
                break;
            case ClassStatType.PrimaryCooldownModifier:
                unitStats.PrimaryCooldownModifier += increase;
                break;
            case ClassStatType.FallGravity:
                unitStats.FallGravity += increase;
                break;
            case ClassStatType.PvPResilience:
                unitStats.PvPResilience += increase;
                break;
            case ClassStatType.BloodDrain:
                unitStats.BloodDrain += increase;
                break;
            case ClassStatType.BonusPhysicalPower:
                unitStats.BonusPhysicalPower += increase;
                break;
            case ClassStatType.BonusSpellPower:
                unitStats.BonusSpellPower += increase;
                break;
            case ClassStatType.CCReduction:
                unitStats.CCReduction += increase;
                break;
            case ClassStatType.SpellCooldownRecoveryRate:
                unitStats.SpellCooldownRecoveryRate += increase;
                break;
            case ClassStatType.WeaponCooldownRecoveryRate:
                unitStats.WeaponCooldownRecoveryRate += increase;
                break;
            case ClassStatType.UltimateCooldownRecoveryRate:
                unitStats.UltimateCooldownRecoveryRate += increase;
                break;
            case ClassStatType.MinionDamage:
                unitStats.MinionDamage += increase;
                break;
            case ClassStatType.DamageReduction:
                unitStats.DamageReduction += increase;
                break;
            case ClassStatType.HealingReceived:
                unitStats.HealingReceived += increase;
                break;
            case ClassStatType.IncreasedShieldEfficiency:
                unitStats.IncreasedShieldEfficiency += increase;
                break;
            case ClassStatType.BloodEfficiency:
                unitStats.BloodEfficiency += increase;
                break;
            case ClassStatType.InventorySlots:
                unitStats.InventorySlots += (int)increase;
                break;
            case ClassStatType.SilverCoinResistance:
                unitStats.SilverCoinResistance += increase;
                break;
            case ClassStatType.TravelCooldownRecoveryRate:
                unitStats.TravelCooldownRecoveryRate += increase;
                break;
            case ClassStatType.ReducedBloodDrain:
                unitStats.ReducedBloodDrain += increase;
                break;
            case ClassStatType.BonusMaxHealth:
                unitStats.BonusMaxHealth += (int)increase;
                break;
            case ClassStatType.BonusMovementSpeed:
                unitStats.BonusMovementSpeed += increase;
                break;
            case ClassStatType.BonusShapeshiftMovementSpeed:
                unitStats.BonusShapeshiftMovementSpeed += increase;
                break;
            case ClassStatType.BonusMountMovementSpeed:
                unitStats.BonusMountMovementSpeed += increase;
                break;
            case ClassStatType.UltimateEfficiency:
                unitStats.UltimateEfficiency += increase;
                break;
            case ClassStatType.SpellFreeCast:
                unitStats.SpellFreeCast += increase;
                break;
            case ClassStatType.WeaponFreeCast:
                unitStats.WeaponFreeCast += increase;
                break;
            case ClassStatType.WeaponSkillPower:
                unitStats.WeaponSkillPower += increase;
                break;
            case ClassStatType.FeedCooldownRecoveryRate:
                unitStats.FeedCooldownRecoveryRate += increase;
                break;
            case ClassStatType.BloodMendHealEfficiency:
                unitStats.BloodMendHealEfficiency += increase;
                break;
            case ClassStatType.DemountProtection:
                unitStats.DemountProtection += increase;
                break;
            case ClassStatType.BloodDrainMultiplier:
                unitStats.BloodDrainMultiplier += increase;
                break;
            case ClassStatType.CorruptionDamageReduction:
                unitStats.CorruptionDamageReduction += increase;
                break;
            default:
                Core.Log.LogWarning($"Unsupported ClassStatType: {statType}");
                break;
        }

        EntityManager.SetComponentData(playerCharacter, unitStats);
        return increase;
    }

    private static void RemoveStatModifier(Entity playerCharacter, ClassStatType statType, float value)
    {
        var unitStats = EntityManager.GetComponentData<UnitStats>(playerCharacter);

        switch (statType)
        {
            case ClassStatType.PhysicalPower:
                unitStats.PhysicalPower -= (int)value;
                break;
            case ClassStatType.ResourcePower:
                unitStats.ResourcePower -= (int)value;
                break;
            case ClassStatType.SiegePower:
                unitStats.SiegePower -= (int)value;
                break;
            case ClassStatType.ResourceYield:
                unitStats.ResourceYield -= value;
                break;
            case ClassStatType.MaxHealth:
                unitStats.MaxHealth -= (int)value;
                break;
            case ClassStatType.MovementSpeed:
                unitStats.MovementSpeed -= value;
                break;
            case ClassStatType.CooldownRecoveryRate:
                unitStats.SpellCooldownRecoveryRate -= value;
                unitStats.WeaponCooldownRecoveryRate -= value;
                break;
            case ClassStatType.PhysicalResistance:
                unitStats.PhysicalResistance -= value;
                break;
            case ClassStatType.FireResistance:
                unitStats.FireResistance -= value;
                break;
            case ClassStatType.HolyResistance:
                unitStats.HolyResistance -= value;
                break;
            case ClassStatType.SilverResistance:
                unitStats.SilverResistance -= value;
                break;
            case ClassStatType.SunChargeTime:
                unitStats.SunChargeTime -= value;
                break;
            case ClassStatType.SunResistance:
                unitStats.SunResistance -= value;
                break;
            case ClassStatType.GarlicResistance:
                unitStats.GarlicResistance -= value;
                break;
            case ClassStatType.Vision:
                unitStats.Vision -= value;
                break;
            case ClassStatType.SpellResistance:
                unitStats.SpellResistance -= value;
                break;
            case ClassStatType.Radial_SpellResistance:
                unitStats.Radial_SpellResistance -= value;
                break;
            case ClassStatType.SpellPower:
                unitStats.SpellPower -= (int)value;
                break;
            case ClassStatType.PassiveHealthRegen:
                unitStats.PassiveHealthRegen -= value;
                break;
            case ClassStatType.PhysicalLifeLeech:
                unitStats.PhysicalLifeLeech -= value;
                break;
            case ClassStatType.SpellLifeLeech:
                unitStats.SpellLifeLeech -= value;
                break;
            case ClassStatType.PhysicalCriticalStrikeChance:
                unitStats.PhysicalCriticalStrikeChance -= value;
                break;
            case ClassStatType.PhysicalCriticalStrikeDamage:
                unitStats.PhysicalCriticalStrikeDamage -= value;
                break;
            case ClassStatType.SpellCriticalStrikeChance:
                unitStats.SpellCriticalStrikeChance -= value;
                break;
            case ClassStatType.SpellCriticalStrikeDamage:
                unitStats.SpellCriticalStrikeDamage -= value;
                break;
            case ClassStatType.AbilityAttackSpeed:
                unitStats.AbilityAttackSpeed -= value;
                break;
            case ClassStatType.DamageVsUndeads:
                unitStats.DamageVsUndeads -= value;
                break;
            case ClassStatType.DamageVsHumans:
                unitStats.DamageVsHumans -= value;
                break;
            case ClassStatType.DamageVsDemons:
                unitStats.DamageVsDemons -= value;
                break;
            case ClassStatType.DamageVsMechanical:
                unitStats.DamageVsMechanical -= value;
                break;
            case ClassStatType.DamageVsBeasts:
                unitStats.DamageVsBeasts -= value;
                break;
            case ClassStatType.DamageVsCastleObjects:
                unitStats.DamageVsCastleObjects -= value;
                break;
            case ClassStatType.DamageVsVampires:
                unitStats.DamageVsVampires -= value;
                break;
            case ClassStatType.ResistVsUndeads:
                unitStats.ResistVsUndeads -= value;
                break;
            case ClassStatType.ResistVsHumans:
                unitStats.ResistVsHumans -= value;
                break;
            case ClassStatType.ResistVsDemons:
                unitStats.ResistVsDemons -= value;
                break;
            case ClassStatType.ResistVsMechanical:
                unitStats.ResistVsMechanical -= value;
                break;
            case ClassStatType.ResistVsBeasts:
                unitStats.ResistVsBeasts -= value;
                break;
            case ClassStatType.ResistVsCastleObjects:
                unitStats.ResistVsCastleObjects -= value;
                break;
            case ClassStatType.ResistVsVampires:
                unitStats.ResistVsVampires -= value;
                break;
            case ClassStatType.DamageVsWood:
                unitStats.DamageVsWood -= value;
                break;
            case ClassStatType.DamageVsMineral:
                unitStats.DamageVsMineral -= value;
                break;
            case ClassStatType.DamageVsVegetation:
                unitStats.DamageVsVegetation -= value;
                break;
            case ClassStatType.DamageVsLightArmor:
                unitStats.DamageVsLightArmor -= value;
                break;
            case ClassStatType.DamageVsVBloods:
                unitStats.DamageVsVBloods -= value;
                break;
            case ClassStatType.DamageVsMagic:
                unitStats.DamageVsMagic -= value;
                break;
            case ClassStatType.ReducedResourceDurabilityLoss:
                unitStats.ReducedResourceDurabilityLoss -= value;
                break;
            case ClassStatType.PrimaryAttackSpeed:
                unitStats.PrimaryAttackSpeed -= value;
                break;
            case ClassStatType.ImmuneToHazards:
                unitStats.ImmuneToHazards -= value;
                break;
            case ClassStatType.PrimaryLifeLeech:
                unitStats.PrimaryLifeLeech -= value;
                break;
            case ClassStatType.HealthRecovery:
                unitStats.HealthRecovery -= (int)value;
                break;
            case ClassStatType.PrimaryCooldownModifier:
                unitStats.PrimaryCooldownModifier -= value;
                break;
            case ClassStatType.FallGravity:
                unitStats.FallGravity -= value;
                break;
            case ClassStatType.PvPResilience:
                unitStats.PvPResilience -= value;
                break;
            case ClassStatType.BloodDrain:
                unitStats.BloodDrain -= value;
                break;
            case ClassStatType.BonusPhysicalPower:
                unitStats.BonusPhysicalPower -= value;
                break;
            case ClassStatType.BonusSpellPower:
                unitStats.BonusSpellPower -= value;
                break;
            case ClassStatType.CCReduction:
                unitStats.CCReduction -= value;
                break;
            case ClassStatType.SpellCooldownRecoveryRate:
                unitStats.SpellCooldownRecoveryRate -= value;
                break;
            case ClassStatType.WeaponCooldownRecoveryRate:
                unitStats.WeaponCooldownRecoveryRate -= value;
                break;
            case ClassStatType.UltimateCooldownRecoveryRate:
                unitStats.UltimateCooldownRecoveryRate -= value;
                break;
            case ClassStatType.MinionDamage:
                unitStats.MinionDamage -= value;
                break;
            case ClassStatType.DamageReduction:
                unitStats.DamageReduction -= value;
                break;
            case ClassStatType.HealingReceived:
                unitStats.HealingReceived -= value;
                break;
            case ClassStatType.IncreasedShieldEfficiency:
                unitStats.IncreasedShieldEfficiency -= value;
                break;
            case ClassStatType.BloodEfficiency:
                unitStats.BloodEfficiency -= value;
                break;
            case ClassStatType.InventorySlots:
                unitStats.InventorySlots -= (int)value;
                break;
            case ClassStatType.SilverCoinResistance:
                unitStats.SilverCoinResistance -= value;
                break;
            case ClassStatType.TravelCooldownRecoveryRate:
                unitStats.TravelCooldownRecoveryRate -= value;
                break;
            case ClassStatType.ReducedBloodDrain:
                unitStats.ReducedBloodDrain -= value;
                break;
            case ClassStatType.BonusMaxHealth:
                unitStats.BonusMaxHealth -= (int)value;
                break;
            case ClassStatType.BonusMovementSpeed:
                unitStats.BonusMovementSpeed -= value;
                break;
            case ClassStatType.BonusShapeshiftMovementSpeed:
                unitStats.BonusShapeshiftMovementSpeed -= value;
                break;
            case ClassStatType.BonusMountMovementSpeed:
                unitStats.BonusMountMovementSpeed -= value;
                break;
            case ClassStatType.UltimateEfficiency:
                unitStats.UltimateEfficiency -= value;
                break;
            case ClassStatType.SpellFreeCast:
                unitStats.SpellFreeCast -= value;
                break;
            case ClassStatType.WeaponFreeCast:
                unitStats.WeaponFreeCast -= value;
                break;
            case ClassStatType.WeaponSkillPower:
                unitStats.WeaponSkillPower -= value;
                break;
            case ClassStatType.FeedCooldownRecoveryRate:
                unitStats.FeedCooldownRecoveryRate -= value;
                break;
            case ClassStatType.BloodMendHealEfficiency:
                unitStats.BloodMendHealEfficiency -= value;
                break;
            case ClassStatType.DemountProtection:
                unitStats.DemountProtection -= value;
                break;
            case ClassStatType.BloodDrainMultiplier:
                unitStats.BloodDrainMultiplier -= value;
                break;
            case ClassStatType.CorruptionDamageReduction:
                unitStats.CorruptionDamageReduction -= value;
                break;
            default:
                Core.Log.LogWarning($"Unsupported ClassStatType for removal: {statType}");
                break;
        }

        EntityManager.SetComponentData(playerCharacter, unitStats);
    }

    public static void ReplyClassAttributes(ChatCommandContext ctx, PlayerClass playerClass)
    {
        var attributes = GetClassAttributes(playerClass);
        var buffs = GetClassBuffs(playerClass);

        if (attributes.Count == 0 && buffs.Count == 0)
        {
            LocalizationService.HandleReply(ctx, $"Nenhum atributo ou buff configurado para {FormatClassName(playerClass)}");
            return;
        }

        var attributeLines = attributes
            .Select(kvp => $"<color=yellow>{kvp.Key}</color>: <color=white>{kvp.Value:F2}</color>")
            .ToList();

        var buffLines = buffs
            .Select((buff, idx) => $"Buff {idx + 1}: <color=cyan>{buff}</color>")
            .ToList();

        var allLines = new List<string>();
        if (attributeLines.Count > 0)
        {
            allLines.Add($"<color=green>═ Atributos ═</color>");
            allLines.AddRange(attributeLines);
        }
        if (buffLines.Count > 0)
        {
            allLines.Add($"<color=green>═ Buffs ═</color>");
            allLines.AddRange(buffLines);
        }

        LocalizationService.HandleReply(ctx, $"<color=green>Configurações de {FormatClassName(playerClass)}:</color>\n{string.Join("\n", allLines)}");
    }

    private static string FormatClassName(PlayerClass playerClass) => playerClass switch
    {
        PlayerClass.Luciferius => "<color=#FF6B6B>Luciferius</color>",
        PlayerClass.Valentius => "<color=#4ECDC4>Valentius</color>",
        PlayerClass.VampireLord => "<color=#C0392B>Vampire Lord</color>",
        PlayerClass.ShadowBlade => "<color=#2C3E50>Shadow Blade</color>",
        PlayerClass.ArcaneSorcerer => "<color=#9B59B6>Arcane Sorcerer</color>",
        PlayerClass.DeathMage => "<color=#34495E>Death Mage</color>",
        _ => playerClass.ToString()
    };
}

