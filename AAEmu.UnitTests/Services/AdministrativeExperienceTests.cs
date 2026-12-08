using System.Reflection;
using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Features;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.UnitTests.Utils.Mocks;

namespace AAEmu.UnitTests.Services;

[NotInParallel]
public class AdministrativeExperienceTests
{
    [Test]
    public async Task AdministrativeDelta_BypassesHundredfoldRate_OrdinaryXpStillUsesIt()
    {
        var singleton = typeof(Singleton<ExperienceManager>).GetField("s_instance", BindingFlags.NonPublic | BindingFlags.Static)!;
        var features = typeof(FeaturesManager).GetField("<Fsets>k__BackingField", BindingFlags.NonPublic | BindingFlags.Static)!;
        var previousExperience = singleton.GetValue(null);
        var previousFeatures = features.GetValue(null);
        var previousRate = AppConfiguration.Instance.World.ExpRate;
        try
        {
            var experience = new ExperienceManager();
            var loader = Mock.Of<IExperienceLevelTemplateLoader>();
            loader.Load().Returns(Enumerable.Range(1, 55).Select(level => new ExperienceLevelTemplate
            {
                Level = (byte)level,
                TotalExp = level <= 15 ? (level - 1) * 9500 : 133000 + (level - 15) * 200000
            }));
            experience.Load(loader.Object, 55, 55);
            singleton.SetValue(null, experience);
            features.SetValue(null, new FeatureSet());
            AppConfiguration.Instance.World.ExpRate = 100;
            var character = new CharacterMock { Level = 15,
                Ability1 = AbilityType.None, Ability2 = AbilityType.None, Ability3 = AbilityType.None };
            typeof(Character).GetProperty(nameof(Character.Experience))!.SetValue(character, 46200);
            character.Abilities = new CharacterAbilities(character);
            character.AddUnscaledExp(86800, true);
            await Assert.That(character.Experience).IsEqualTo(133000);
            await Assert.That(character.Level).IsEqualTo((byte)15);
            character.AddExp(1, true);
            await Assert.That(character.Experience).IsEqualTo(133100);
        }
        finally
        {
            AppConfiguration.Instance.World.ExpRate = previousRate;
            singleton.SetValue(null, previousExperience);
            features.SetValue(null, previousFeatures);
        }
    }
}
