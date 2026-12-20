// Copyright 2026 shincad
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;

/// Korean, Japanese or English, following the Windows display language. MUSEDIVE_LANG=ko|ja|en overrides it.
/// The project builds with invariant globalization, so the language comes from Windows itself.
static class Text
{
    enum Language { English, Korean, Japanese }

    [DllImport("kernel32.dll")]
    static extern ushort GetUserDefaultUILanguage();

    static readonly Language Current = Detect();

    static Language Detect()
    {
        switch (Environment.GetEnvironmentVariable("MUSEDIVE_LANG")?.Trim().ToLowerInvariant())
        {
            case "ko": return Language.Korean;
            case "ja": return Language.Japanese;
            case "en": return Language.English;
        }
        return (GetUserDefaultUILanguage() & 0x3ff) switch
        {
            0x12 => Language.Korean,
            0x11 => Language.Japanese,
            _ => Language.English,
        };
    }

    public static string L(string ko, string en, string ja) => Current switch
    {
        Language.Korean => ko,
        Language.Japanese => ja,
        _ => en,
    };
}
