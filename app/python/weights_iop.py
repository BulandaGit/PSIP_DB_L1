# Wagi w przedziale od -1 do +1.
# Klucze odpowiadają warstwom w naszej bazie.
#
# Podstawa:
# drogi +0.7, lasy -0.8, wody -1.0:
# Pokonieczny (2018), tabela 1; zgodnie z poleceniem.
# budynki -0.8: zgodnie z poleceniem.
# Pozostałe wartości: robocze założenia modelu laboratoryjnego.

WEIGHTS = {
    # Podział administracyjny i miejscowości:
    # granice i nazwy nie są fizycznymi przeszkodami.
    "ot_adja_a": 0.0,
    "ot_adms_a": 0.0,
    "ot_adms_p": 0.0,

    # Budynki, budowle i urządzenia.
    "ot_bubd_a": -0.8,  # Budynki.
    "ot_buhd_l": -0.6,  # Budowle hydrotechniczne.
    "ot_buib_a": -0.5,  # Inne budowle — powierzchnie.
    "ot_buib_l": -0.5,  # Inne budowle — linie.
    "ot_buin_l": 0.0,   # Mieszane budowle inżynierskie.
    "ot_buit_a": -0.3,  # Inne urządzenia techniczne.
    "ot_buit_p": -0.3,
    "ot_busp_a": -0.5,  # Budowle sportowe.
    "ot_busp_l": -0.5,
    "ot_butr_l": 0.0,   # Urządzenia transportowe:
                       # bez rozróżnienia rodzaju — neutralne.
    "ot_buuo_l": -0.5,  # Umocnienia drogowe, kolejowe i wodne.
    "ot_buwt_p": -0.3,  # Wysokie budowle techniczne.
    "ot_buzm_l": -0.6,  # Budowle ziemne.
    "ot_buzt_a": -0.8,  # Zbiorniki techniczne.
    "ot_buzt_p": -0.8,

    # Kompleksy użytkowania terenu.
    "ot_kuho_a": -0.4,  # Kompleksy hotelarskie.
    "ot_kuhu_a": -0.4,  # Bazary i targowiska.
    "ot_kuko_a": 0.0,   # Mieszane kompleksy komunikacyjne.
    "ot_kuko_p": 0.0,
    "ot_kumn_a": -0.8,  # Osiedla mieszkaniowe.
    "ot_kuos_a": -0.5,  # Kompleksy oświatowe.
    "ot_kuoz_a": -0.5,  # Ochrona zdrowia i opieka społeczna.
    "ot_kupg_a": -0.8,  # Kompleksy przemysłowo-gospodarcze.
    "ot_kupg_p": -0.8,
    "ot_kusc_a": -0.6,  # Kompleksy sakralne i cmentarze.
    "ot_kusk_a": -0.3,  # Kompleksy sportowe i rekreacyjne.
    "ot_kuza_a": -0.5,  # Kompleksy zabytkowo-historyczne.

    # Pozostałe obiekty.
    "ot_oikm_l": 0.0,   # Mieszane obiekty związane z komunikacją.
    "ot_oikm_p": 0.0,
    "ot_oimk_a": -0.9,  # Mokradła.
    "ot_oior_a": -0.2,  # Obiekty orientacyjne.
    "ot_oior_l": -0.2,
    "ot_oior_p": -0.2,
    "ot_oipr_l": -0.4,  # Obiekty przyrodnicze.
    "ot_oipr_p": -0.4,
    "ot_oisz_a": -0.7,  # Szuwary.

    # Pokrycie terenu.
    "ot_ptgn_a": 0.0,   # Grunty nieużytkowane:
                       # brak informacji o stanie podłoża.
    "ot_ptkm_a": 0.3,   # Tereny komunikacyjne.
    "ot_ptlz_a": -0.8,  # Tereny leśne i zadrzewione.
    "ot_ptnz_a": 0.0,   # Inne tereny niezabudowane:
                       # zróżnicowane warunki przejazdu.
    "ot_ptpl_a": 0.5,   # Place.
    "ot_ptrk_a": -0.5,  # Roślinność krzewiasta.
    "ot_ptso_a": -0.8,  # Składowiska odpadów.
    "ot_pttr_a": 0.3,   # Trawy i uprawy rolne:
                       # założenie dogodnych warunków podłoża.
    "ot_ptut_a": -0.4,  # Uprawy trwałe, np. sady.
    "ot_ptwp_a": -1.0,  # Wody powierzchniowe, w tym jeziora.
    "ot_ptwz_a": -0.8,  # Wyrobiska i zwałowiska.
    "ot_ptzb_a": -0.8,  # Tereny zabudowane.

    # Sieć komunikacyjna.
    "ot_skdr_l": 0.7,   # Drogi.
    "ot_skjz_l": 0.7,   # Jezdnie.
    "ot_skpp_l": 0.3,   # Przeprawy — zakładamy dostępność.
    "ot_skrp_l": 0.2,   # Ciągi piesze i rowerowe:
                       # słabszy wpływ niż drogi.
    "ot_skrw_p": 0.7,   # Ronda i węzły drogowe.
    "ot_sktr_l": -0.5,  # Tory jako przeszkody dla ruchu kołowego.

    # Sieć uzbrojenia terenu.
    "ot_suln_l": 0.0,   # Sama długość linii napowietrznej
                       # nie opisuje przeszkód na gruncie.
    "ot_supr_l": 0.0,   # Przewody rurowe:
                       # brak rozróżnienia sposobu przebiegu.

    # Sieć wodna.
    "ot_swrm_l": -0.6,  # Rowy melioracyjne.
    "ot_swrs_l": -0.9,  # Rzeki i strumienie.

    # Ochrona przyrody:
    # status ochronny nie jest fizyczną przeszkodą.
    "ot_tcon_a": 0.0,
    "ot_tcpk_a": 0.0,
    "ot_tcpn_a": 0.0,
    "ot_tcrz_a": 0.0,
}

# Sprawdzenie kompletności i zakresu wag.
if len(WEIGHTS) != 65:
    raise ValueError("Słownik powinien zawierać dokładnie 65 warstw.")

if not all(-1.0 <= weight <= 1.0 for weight in WEIGHTS.values()):
    raise ValueError("Każda waga musi należeć do przedziału [-1, 1].")