// SPDX-License-Identifier: GPL-3.0-or-later

namespace Soulbringer.WorldData
{
    // One row of the install catalog (docs/formats/data-map.md): which files it covers, what they hold, who
    // reads them in the original and in the rebuild, and how `sbtool validate data` checks them.
    public class CatalogRule
    {
        public string Pattern;     // lower-case glob over the game-relative path: '*' within a segment, '**' any segments
        public string What;        // what the files hold
        public string Loader;      // original reader (game.exe / ai.dll address), "-" when the game never reads it
        public string Reader;      // rebuild reader class, "" when none
        public string Status;      // parsed | partial | none | unused (the original never reads it) | foreign (not game data)
        public string Validator;   // DataValidator id, "" = not checked by `validate data`

        public CatalogRule(string pattern, string what, string loader, string reader, string status, string validator)
        {
            Pattern = pattern;
            What = what;
            Loader = loader;
            Reader = reader;
            Status = status;
            Validator = validator;
        }
    }
}
