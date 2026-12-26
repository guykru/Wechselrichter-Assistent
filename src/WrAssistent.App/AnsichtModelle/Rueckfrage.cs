using CommunityToolkit.Mvvm.Input;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Eine Frage, die der Rahmen über die ganze Seite legt.</summary>
public sealed class Rueckfrage(string titel, string text, string jaText, string neinText,
    Action ja, Action nein)
{
    public string Titel { get; } = titel;

    public string Text { get; } = text;

    public string JaText { get; } = jaText;

    public string NeinText { get; } = neinText;

    public IRelayCommand Ja { get; } = new RelayCommand(ja);

    public IRelayCommand Nein { get; } = new RelayCommand(nein);
}
