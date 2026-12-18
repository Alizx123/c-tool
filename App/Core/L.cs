namespace CTool.Core;

/// <summary>Language switch. Every visible text is written as L.T("عربي", "English").</summary>
public static class L
{
    public static bool En => Store.Config.Language == "en";
    public static string T(string ar, string en) => En ? en : ar;
}
