using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows.Data;
using System.Windows.Markup;

namespace DersKaydi;

/// <summary>
/// The language of the interface. It follows Windows until the user picks one: Turkish on a Turkish computer and
/// English everywhere else. Both versions of a text stand side by side where it is used.
/// </summary>
public sealed class Texts : INotifyPropertyChanged
{
    /// <summary>The name of the program, in both languages.</summary>
    public const string AppName = "Ders Kaydı";

    public static Texts Current { get; } = new();

    private bool _isTurkish;

    public event PropertyChangedEventHandler? PropertyChanged;

    private Texts()
    {
        string language;
        try
        {
            language = File.ReadAllText(Payload.LanguagePath).Trim();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        }
        _isTurkish = language == "tr";
    }

    public bool IsTurkish
    {
        get => _isTurkish;
        set
        {
            _isTurkish = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsTurkish)));
            try
            {
                File.WriteAllText(Payload.LanguagePath, value ? "tr" : "en");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The choice then lasts until the program closes.
            }
        }
    }

    public static string T(string english, string turkish) => Current._isTurkish ? turkish : english;
}

/// <summary>A text in XAML, which changes with the language.</summary>
public sealed class TExtension : MarkupExtension, IValueConverter
{
    public string En { get; set; } = "";
    public string Tr { get; set; } = "";

    public override object ProvideValue(IServiceProvider services) =>
        new Binding(nameof(Texts.IsTurkish)) { Source = Texts.Current, Converter = this }.ProvideValue(services);

    public object Convert(object value, Type target, object parameter, CultureInfo culture) => (bool)value ? Tr : En;

    public object ConvertBack(object value, Type target, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
