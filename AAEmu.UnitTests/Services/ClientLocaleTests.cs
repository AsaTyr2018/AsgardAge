using System.Text;
using AsgardLauncher;
using Asgard.Companion;

namespace AAEmu.UnitTests.Services;

public sealed class ClientLocaleTests
{
    [Test]
    public async Task NativeSettings_LanguageSwitchPreservesUnrelatedEncodedBytes()
    {
        var video=ClientLocale.Transform("r_width = 1920")+"\r\n";
        var original=Encoding.UTF8.GetBytes("-- UTF-8 settings\r\n"+video+ClientLocale.Transform("locale = zh_cn")+"\r\n");
        var german=ClientLocale.Render(original,"de");var english=ClientLocale.Render(german,"en");
        await Assert.That(Encoding.UTF8.GetString(german)).Contains(video);
        await Assert.That(Encoding.UTF8.GetString(german)).Contains(ClientLocale.Transform("locale = de"));
        await Assert.That(Encoding.UTF8.GetString(english)).Contains(ClientLocale.Transform("locale = en_us"));
        await Assert.That(ClientLocale.Render(english,"en").SequenceEqual(english)).IsTrue();
        Assert.Throws<ArgumentException>(()=>ClientLocale.Render(original,"zh_cn"));
    }
    [Test]
    public async Task NativeSettings_PlainConfigAndDuplicates()
    {
        var plain=Encoding.UTF8.GetBytes("r_width = 1920\nlocale = en_us\n");
        await Assert.That(Encoding.UTF8.GetString(ClientLocale.Render(plain,"de"))).IsEqualTo("r_width = 1920\nlocale = de\n");
        Assert.Throws<InvalidDataException>(()=>ClientLocale.Render(Encoding.UTF8.GetBytes("locale = en_us\nlocale = de\n"),"de"));
        Assert.Throws<InvalidDataException>(()=>ClientLocale.Render(Encoding.UTF8.GetBytes("unrecognized settings"),"de"));
    }
    [Test]
    public async Task ProjectLanguage_DoesNotChangeProtocolStatusOrConcealNewGmNotes()
    {
        var task=new CompanionProjectTask("TASK-1","World & travel","Fix map","Testbereit","P1",[],"Current detail","Old validation");
        var project=new CompanionProject(DateTimeOffset.UtcNow,"test",[task],new(){["de"]=new(){["World & travel"]="Welt & Reisen",["Fix map"]="Karte reparieren",["Old validation"]="Alte Prüfung"}});
        var german=CompanionProjectPresentation.Display(project,"de");
        await Assert.That(german.Tasks[0].Milestone).IsEqualTo("Welt & Reisen");
        await Assert.That(german.Tasks[0].Status).IsEqualTo("Testbereit");
        await Assert.That(german.Tasks[0].Id).IsEqualTo("TASK-1");
        var changed=project with{Tasks=[task with{Validation="A newer GM observation"}]};
        await Assert.That(CompanionProjectPresentation.Display(changed,"de").Tasks[0].Validation).IsEqualTo("A newer GM observation");
        await Assert.That(CompanionProjectPresentation.Display(project,"en").Tasks[0].Title).IsEqualTo("Fix map");
    }
}
