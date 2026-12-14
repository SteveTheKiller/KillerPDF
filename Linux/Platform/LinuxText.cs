// What only the Linux version has to say, in every language the app has. The shared text stays in Strings.
using KillerPDF.Services;

namespace KillerPDF;

internal static class LinuxText
{
    /// <summary>A program this feature runs on is missing, and what its package is called.</summary>
    internal static string NeedsPackage(string program, string debian, string fedora, string arch) =>
        string.Format(NotInstalled[LocaleManager.Current], program) + $"\n\nDebian, Ubuntu: {debian}\nFedora: {fedora}\nArch: {arch}";

    private static readonly Dictionary<Locale, string> NotInstalled = new()
    {
        [Locale.EnUS] = "{0} is not installed. Install it and try again.",
        [Locale.Bn] = "{0} ইনস্টল করা নেই। এটি ইনস্টল করে আবার চেষ্টা করুন।",
        [Locale.CsCZ] = "Program {0} není nainstalován. Nainstalujte jej a zkuste to znovu.",
        [Locale.De] = "{0} ist nicht installiert. Installieren Sie es und versuchen Sie es erneut.",
        [Locale.Es] = "{0} no está instalado. Instálelo e inténtelo de nuevo.",
        [Locale.Fr] = "{0} n'est pas installé. Installez-le et réessayez.",
        [Locale.HuHU] = "A(z) {0} nincs telepítve. Telepítse, és próbálja újra.",
        [Locale.ItIT] = "{0} non è installato. Installalo e riprova.",
        [Locale.JaJP] = "{0} がインストールされていません。インストールしてもう一度お試しください。",
        [Locale.KkKZ] = "{0} орнатылмаған. Оны орнатып, қайталап көріңіз.",
        [Locale.PlPL] = "Program {0} nie jest zainstalowany. Zainstaluj go i spróbuj ponownie.",
        [Locale.RuRU] = "Программа {0} не установлена. Установите её и повторите попытку.",
        [Locale.NbNO] = "{0} er ikke installert. Installer det og prøv igjen.",
        [Locale.PtBR] = "{0} não está instalado. Instale-o e tente novamente.",
        [Locale.TrTR] = "{0} yüklü değil. Yükleyin ve yeniden deneyin.",
        [Locale.UkUA] = "Програму {0} не встановлено. Установіть її і спробуйте ще раз.",
        [Locale.ViVN] = "Chưa cài đặt {0}. Hãy cài đặt rồi thử lại.",
        [Locale.ZhCN] = "未安装 {0}。请安装后重试。",
        [Locale.ZhTW] = "尚未安裝 {0}。請安裝後再試一次。",
        [Locale.SlSI] = "Program {0} ni nameščen. Namestite ga in poskusite znova.",
        [Locale.SvSE] = "{0} är inte installerat. Installera det och försök igen.",
        [Locale.KoKR] = "{0}이(가) 설치되어 있지 않습니다. 설치한 후 다시 시도하세요.",
        [Locale.Ar] = "{0} غير مثبّت. ثبّته ثم حاول مرة أخرى.",
        [Locale.HeIL] = "{0} אינו מותקן. התקן אותו ונסה שוב.",
        [Locale.FaIR] = "{0} نصب نشده است. آن را نصب کنید و دوباره امتحان کنید.",
        [Locale.UrPK] = "{0} انسٹال نہیں ہے۔ اسے انسٹال کریں اور دوبارہ کوشش کریں۔",
        [Locale.HiIN] = "{0} इंस्टॉल नहीं है। इसे इंस्टॉल करें और फिर कोशिश करें।",
        [Locale.IdID] = "{0} belum terinstal. Instal lalu coba lagi.",
    };
}
