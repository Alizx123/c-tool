using System.Windows.Markup;
using CTool.Core;

namespace CTool.Ui;

/// <summary>XAML text in both languages: Text="{ui:T 'عربي', 'English'}".</summary>
public class T : MarkupExtension
{
    public string Ar { get; set; }
    public string En { get; set; }
    public T() { }
    public T(string ar, string en) { Ar = ar; En = en; }
    public override object ProvideValue(IServiceProvider sp) => L.T(Ar, En);
}
