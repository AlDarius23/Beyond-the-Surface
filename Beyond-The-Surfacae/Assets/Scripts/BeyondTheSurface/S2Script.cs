using System.Collections.Generic;

namespace BeyondTheSurface
{
    /// <summary>
    /// Every spoken line of Scenario 2 ("Coada"), exactly as in the script doc.
    /// Voice files are optional: put them in Assets/Resources/Voice/Scenario2/ named S2_&lt;ID&gt;_&lt;Speaker&gt;
    /// (e.g. S2_V03_Elena.wav). Until a file exists the line is shown as a subtitle only.
    /// </summary>
    public static class S2Script
    {
        public const string Elena = "Elena", Ioana = "Ioana", Man = "Barbatul";

        public class Line
        {
            public readonly string id, speaker, text;
            public readonly bool voiceOver;
            public Line(string id, string speaker, string text, bool vo = false) { this.id = id; this.speaker = speaker; this.text = text; voiceOver = vo; }
            public string File => "Voice/Scenario2/S2_" + id + "_" + speaker;
        }

        public static readonly Dictionary<string, Line> L = new Dictionary<string, Line>();
        static void Add(string id, string sp, string text, bool vo = false) { L[id] = new Line(id, sp, text, vo); }

        static S2Script()
        {
            // ---- Act 1: the queue
            Add("E01", Ioana, "Bună seara, doamna Elena! V-am pus deoparte pâinea feliată, cum vă place.");
            Add("E02", Elena, "Mulțumesc, draga mea. Tu ești singura care ține minte.");
            Add("E03", Elena, "Ai văzut ce ploaie? Mă dor genunchii de azi-dimineață. Așa știam și eu, înainte să mă uit la meteo.");
            Add("E04", Ioana, "Bine că v-ați luat fularul roșu.");
            Add("E05", Elena, "Mi l-a cumpărat Mihai. Zicea că roșul se vede de departe, să mă găsească în piață.");
            Add("M01", Man, "Doamne, iar...");
            Add("E06", Elena, "Duminică fac prăjitura cu nucă. Cu coajă de lămâie, multă. Mihai zicea că fără lămâie nu e prăjitură, e pâine dulce.");
            Add("E07", Ioana, "Îmi aduceți și mie o felie?");
            Add("E08", Elena, "Îți aduc două. Una pentru tine și una pentru... ...amândouă pentru tine.");
            Add("I01", Ioana, "Șapte lei și douăzeci, doamna Elena.");
            Add("E09", Elena, "Stai, că am mărunt. Cincizeci... șaizeci... Aoleu, unde mi-s ochelarii?");
            Add("E10", Elena, "Vai, mi-a scăpat un leu...");
            Add("M02", Man, "Mai durează mult? Nu e casa doar a dumneaei.");
            Add("E10b", Elena, "Mulțumesc, puiule. Ochii nu mai sunt ce-au fost.");
            Add("E10c", Elena, "Nu se poate, dragă... Ei, bine. Mulțumesc.");
            Add("E11a", Elena, "Iertați-mă. Iertați-mă, plec acum, nu vă mai țin.");
            Add("I02a", Ioana, "Vine în fiecare zi. Durează trei minute.");
            Add("E11b", Elena, "Gata, gata, am terminat. Mulțumesc, Ioana. Pe mâine.");
            Add("E11c", Elena, "Să ai parte numai de bine, dragă.");
            Add("I02c", Ioana, "Mulțumesc că ați avut răbdare.");
            Add("E12", Elena, "Pe mâine... dacă vrea Dumnezeu.");

            // ---- Act 2: the apartment (Elena's inner voice)
            Add("V01", Elena, "Am ajuns. Bună seara, Mihai.", true);
            Add("V02", Elena, "Tot două farfurii pun. Patruzeci și unu de ani le-am pus pe amândouă. Mâna n-a aflat încă.", true);
            Add("V03", Elena, "Mihai al meu. A plecat în martie. De atunci, în casă vorbește doar ceasul.", true);
            Add("V04", Elena, "Luni: pâine. Marți: pâine. Ioana mă întreabă cum am dormit. E singurul om care mă mai întreabă.", true);
            Add("V05", Elena, "Ana sună de Crăciun. E departe, are copiii ei, are treabă. Înțeleg. Toată lumea are treabă.", true);
            Add("V06", Elena, "Prăjitura o fac tot pentru doi. Jumătate o duc Ioanei. Cealaltă jumătate se usucă pe masă.", true);
            Add("V07", Elena, "Roșu, să mă găsească în piață. Acum nu mai caută nimeni.", true);
            Add("V08a", Elena, "Avea dreptate omul de la coadă. Am ținut lumea în loc. De mâine iau pâinea și plec repede. Să nu mai deranjez pe nimeni.", true);
            Add("V08b", Elena, "Azi n-a zis nimeni nimic. Bine. Nu vreau să fiu o povară.", true);
            Add("V08c", Elena, "Azi m-a ajutat cineva la coadă. Un străin. Trebuie să-i spun lui Mihai... ...ce prostie. Cui să-i spun.", true);
            Add("V09", Elena, "Trei minute. Azi am vorbit trei minute cu cineva.", true);
        }

        // ---- the player's choices: shown as text, then voiced as P01..P04 (S2_P0x_Jucator) once chosen
        public const string A1 = "Mai durează mult?";
        public const string A2 = "Haideți, doamnă, mai avem și noi treabă!";
        public const string B1 = "Nu sunteți singură în magazin!";
        public const string B2 = "Lăsați, plătesc eu restul.";

        public const string FinalCard = "Ce ți s-a părut o întârziere de trei minute a fost singura ei conversație din toată ziua.";
    }
}
