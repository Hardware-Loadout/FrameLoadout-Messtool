using System;
using System.Windows.Data;
using System.Windows.Markup;

namespace FrameLoadout.UI;

/// <summary>
/// Text in beiden Sprachen direkt im Fenster: Text="{ui:Tr 'Messung starten', 'Start measuring'}".
/// Wird die Sprache umgestellt, wechselt der Text sofort.
/// </summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class Tr : MarkupExtension
{
    public Tr() { }

    public Tr(string de, string en)
    {
        De = de;
        En = en;
    }

    [ConstructorArgument("de")]
    public string De { get; set; } = "";

    [ConstructorArgument("en")]
    public string En { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding(nameof(Lang.German))
        {
            Source = Lang.Current,
            Mode = BindingMode.OneWay,
            Converter = new LangConverter(De, En),
        }.ProvideValue(serviceProvider);
}
