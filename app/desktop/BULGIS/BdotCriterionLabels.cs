using System;
using System.Collections.Generic;

namespace PsipGis
{
    internal static class BdotCriterionLabels
    {
        // Classes in the BDOT10k dataset used by the IOP analysis.
        // https://eli.gov.pl/api/acts/DU/2021/1412/text/O/D20211412.pdf
        private static readonly Dictionary<string, string> ObjectNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "adja", "Jednostki administracyjne" },
            { "adms", "Miejscowości" },
            { "bubd", "Budynki" },
            { "buhd", "Budowle hydrotechniczne (np. jazy i zapory)" },
            { "buib", "Inne budowle (np. perony i rampy)" },
            { "buin", "Budowle inżynierskie (np. mosty i wiadukty)" },
            { "buit", "Inne urządzenia techniczne (np. transformatory)" },
            { "busp", "Budowle sportowe (np. bieżnie i korty)" },
            { "butr", "Urządzenia transportowe (np. wyciągi)" },
            { "buuo", "Umocnienia przy drogach, torach i wodach" },
            { "buwt", "Wysokie budowle techniczne (np. maszty)" },
            { "buzm", "Budowle ziemne (np. nasypy i wały)" },
            { "buzt", "Zbiorniki techniczne (np. osadniki)" },
            { "kuho", "Hotele, kempingi i ośrodki wypoczynkowe" },
            { "kuhu", "Bazary i targowiska" },
            { "kuko", "Kompleksy komunikacyjne (np. dworce i parkingi)" },
            { "kumn", "Osiedla mieszkaniowe" },
            { "kuos", "Kompleksy oświatowe (np. szkoły i uczelnie)" },
            { "kuoz", "Kompleksy ochrony zdrowia i opieki społecznej" },
            { "kupg", "Kompleksy przemysłowe i gospodarcze" },
            { "kusc", "Zespoły sakralne i cmentarze" },
            { "kusk", "Tereny sportowe i rekreacyjne" },
            { "kuza", "Kompleksy zabytkowe i historyczne" },
            { "oikm", "Inne obiekty związane z transportem" },
            { "oimk", "Mokradła (bagna i tereny podmokłe)" },
            { "oior", "Obiekty orientacyjne (np. pomniki i kapliczki)" },
            { "oipr", "Obiekty przyrodnicze (np. drzewa i głazy)" },
            { "oisz", "Szuwary (roślinność przybrzeżna)" },
            { "ptgn", "Grunty nieużytkowane" },
            { "ptkm", "Tereny komunikacyjne (np. pod drogami i torami)" },
            { "ptlz", "Lasy i tereny zadrzewione" },
            { "ptnz", "Pozostałe tereny niezabudowane" },
            { "ptpl", "Place" },
            { "ptrk", "Roślinność krzewiasta" },
            { "ptso", "Składowiska odpadów" },
            { "pttr", "Trawy i uprawy rolne" },
            { "ptut", "Uprawy trwałe (np. sady)" },
            { "ptwp", "Wody powierzchniowe" },
            { "ptwz", "Wyrobiska i zwałowiska" },
            { "ptzb", "Zabudowa" },
            { "skdr", "Drogi" },
            { "skjz", "Jezdnie" },
            { "skpp", "Przeprawy" },
            { "skrp", "Ciągi piesze i rowerowe" },
            { "skrw", "Ronda i węzły drogowe" },
            { "sktr", "Tory kolejowe, tramwajowe i metra" },
            { "suln", "Linie elektroenergetyczne" },
            { "supr", "Przewody rurowe" },
            { "swrm", "Rowy melioracyjne" },
            { "swrs", "Rzeki i strumienie" },
            { "tcon", "Obszary Natura 2000" },
            { "tcpk", "Parki krajobrazowe" },
            { "tcpn", "Parki narodowe" },
            { "tcrz", "Rezerwaty przyrody" }
        };

        public static string BaseField(string field)
        {
            return field.EndsWith("_norm", StringComparison.Ordinal) ? field.Substring(0, field.Length - "_norm".Length) : field;
        }

        public static string Caption(string field)
        {
            string code = BaseField(field);
            string[] parts = code.Split('_');
            string name;
            if (parts.Length < 4 || parts[0] != "ot" || !ObjectNames.TryGetValue(parts[1], out name))
                return code;

            if (code.EndsWith("_area_m2", StringComparison.Ordinal)) return name + " — powierzchnia (m²)";
            if (code.EndsWith("_length_m", StringComparison.Ordinal)) return name + " — długość (m)";
            if (code.EndsWith("_count", StringComparison.Ordinal)) return name + " — liczba punktów";
            return code;
        }
    }
}
