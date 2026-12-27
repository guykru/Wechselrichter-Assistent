using CommunityToolkit.Mvvm.Input;
using WrAssistent.App.Demo;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Der Bereich «Einstellungen». Bis jetzt gibt es hier nur den Demo-Modus.</summary>
public sealed partial class EinstellungenModell(HauptModell haupt)
{
    public bool IstDemo => haupt.IstDemo;

    public string Stand => IstDemo ? "eingeschaltet" : "ausgeschaltet";

    [RelayCommand]
    private void Einschalten() => haupt.FrageDemo(Demoschritt.Einschalten);

    [RelayCommand]
    private void Beenden() => haupt.FrageDemo(Demoschritt.Beenden);

    [RelayCommand]
    private void Zuruecksetzen() => haupt.FrageDemo(Demoschritt.Zuruecksetzen);
}

/// <summary>Steht im Demo-Modus anstelle eines Bereichs, der die echten Daten betrifft.</summary>
public sealed partial class DemosperreModell(HauptModell haupt, string bereich)
{
    public string Text => $"«{bereich}» betrifft deine echten Daten. Beende zuerst den Demo-Modus.";

    [RelayCommand]
    private void Beenden() => haupt.FrageDemo(Demoschritt.Beenden);
}
