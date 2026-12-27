/* The KillerSetup download on every Killer app site, in every language. Family copy, keep every site's file identical.
   The English text is in the pages. Load after the site's own i18n files and before its main script:
   <script src="killersetup.js?v=1" data-app="KillerScan"></script> */
(function () {
  var tag = document.currentScript, app = (tag && tag.getAttribute('data-app')) || 'KillerPDF';
  var keys = ['kset_get', 'kset_for', 'kset_linux', 'kset_only', 'kset_lead', 'kset_sub'];
  var texts = {
  de: ['KillerSetup herunterladen', 'Für Windows, {app} ist ausgewählt', 'KillerSetup für Linux', 'Nur {app}, ohne KillerSetup', 'KillerSetup richtet das Repository der Killer Tools ein und installiert die Apps, die Sie auswählen. Ihr System hält sie aktuell.', 'Nur {app}'],
  fr: ['Télécharger KillerSetup', 'Pour Windows, avec {app} sélectionné', 'KillerSetup pour Linux', 'Uniquement {app}, sans KillerSetup', 'KillerSetup ajoute le dépôt Killer Tools et installe les applications que vous choisissez. Votre système les garde à jour.', 'Uniquement {app}'],
  es: ['Descargar KillerSetup', 'Para Windows, con {app} seleccionado', 'KillerSetup para Linux', 'Solo {app}, sin KillerSetup', 'KillerSetup añade el repositorio de Killer Tools e instala las aplicaciones que elijas. Tu sistema las mantiene al día.', 'Solo {app}'],
  it: ['Scarica KillerSetup', 'Per Windows, con {app} selezionato', 'KillerSetup per Linux', 'Solo {app}, senza KillerSetup', 'KillerSetup aggiunge il repository Killer Tools e installa le app che scegli. Il sistema le tiene aggiornate.', 'Solo {app}'],
  pt: ['Baixar o KillerSetup', 'Para Windows, com o {app} selecionado', 'KillerSetup para Linux', 'Só o {app}, sem o KillerSetup', 'O KillerSetup adiciona o repositório Killer Tools e instala os aplicativos que você escolher. O sistema os mantém atualizados.', 'Só o {app}'],
  nb: ['Last ned KillerSetup', 'For Windows, med {app} valgt', 'KillerSetup for Linux', 'Bare {app}, uten KillerSetup', 'KillerSetup legger til pakkearkivet til Killer Tools og installerer appene du velger. Systemet holder dem oppdatert.', 'Bare {app}'],
  sv: ['Ladda ner KillerSetup', 'För Windows, med {app} markerat', 'KillerSetup för Linux', 'Bara {app}, utan KillerSetup', 'KillerSetup lägger till Killer Tools paketförråd och installerar de appar du väljer. Systemet håller dem uppdaterade.', 'Bara {app}'],
  pl: ['Pobierz KillerSetup', 'Dla Windows, z zaznaczonym {app}', 'KillerSetup dla Linuksa', 'Tylko {app}, bez KillerSetup', 'KillerSetup dodaje repozytorium Killer Tools i instaluje wybrane aplikacje. System dba o ich aktualizacje.', 'Tylko {app}'],
  cs: ['Stáhnout KillerSetup', 'Pro Windows, s vybranou aplikací {app}', 'KillerSetup pro Linux', 'Jen {app}, bez KillerSetup', 'KillerSetup přidá repozitář Killer Tools a nainstaluje aplikace, které si vyberete. Systém je pak udržuje aktuální.', 'Jen {app}'],
  sl: ['Prenesi KillerSetup', 'Za Windows, z izbranim programom {app}', 'KillerSetup za Linux', 'Samo {app}, brez KillerSetup', 'KillerSetup doda skladišče Killer Tools in namesti programe, ki jih izbereš. Sistem skrbi, da so posodobljeni.', 'Samo {app}'],
  hu: ['A KillerSetup letöltése', 'Windowsra, a(z) {app} kijelölve', 'KillerSetup Linuxra', 'Csak a(z) {app}, KillerSetup nélkül', 'A KillerSetup hozzáadja a Killer Tools csomagtárolóját, és telepíti a kiválasztott alkalmazásokat. A rendszer naprakészen tartja őket.', 'Csak a(z) {app}'],
  tr: ['KillerSetup\'ı indir', 'Windows için, {app} seçili', 'Linux için KillerSetup', 'KillerSetup olmadan yalnızca {app}', 'KillerSetup, Killer Tools deposunu ekler ve seçtiğiniz uygulamaları yükler. Sisteminiz de onları güncel tutar.', 'Yalnızca {app}'],
  ru: ['Скачать KillerSetup', 'Для Windows, {app} уже выбран', 'KillerSetup для Linux', 'Только {app}, без KillerSetup', 'KillerSetup добавляет репозиторий Killer Tools и устанавливает выбранные приложения. Система сама их обновляет.', 'Только {app}'],
  uk: ['Завантажити KillerSetup', 'Для Windows, {app} уже вибрано', 'KillerSetup для Linux', 'Лише {app}, без KillerSetup', 'KillerSetup додає репозиторій Killer Tools і встановлює вибрані програми. Система сама їх оновлює.', 'Лише {app}'],
  kk: ['KillerSetup жүктеп алу', 'Windows үшін, {app} таңдалған', 'Linux үшін KillerSetup', 'Тек {app}, KillerSetup-сыз', 'KillerSetup бағдарламасы Killer Tools репозиторийін қосып, сіз таңдаған қолданбаларды орнатады. Жүйе оларды жаңартып отырады.', 'Тек {app}'],
  vi: ['Tải KillerSetup', 'Cho Windows, đã chọn sẵn {app}', 'KillerSetup cho Linux', 'Chỉ {app}, không có KillerSetup', 'KillerSetup thêm kho Killer Tools và cài các ứng dụng bạn chọn. Hệ thống sẽ giữ chúng luôn cập nhật.', 'Chỉ {app}'],
  id: ['Unduh KillerSetup', 'Untuk Windows, dengan {app} terpilih', 'KillerSetup untuk Linux', 'Hanya {app}, tanpa KillerSetup', 'KillerSetup menambahkan repositori Killer Tools dan menginstal aplikasi yang Anda pilih. Sistem Anda menjaganya tetap terbaru.', 'Hanya {app}'],
  ja: ['KillerSetup をダウンロード', 'Windows 用、{app} を選択済み', 'Linux 版 KillerSetup', 'KillerSetup を使わず {app} だけ', 'KillerSetup は Killer Tools のリポジトリを追加し、選んだアプリをインストールします。その後の更新はシステムが行います。', '{app} だけ'],
  ko: ['KillerSetup 다운로드', 'Windows용, {app} 선택됨', 'Linux용 KillerSetup', 'KillerSetup 없이 {app}만', 'KillerSetup은 Killer Tools 저장소를 추가하고 선택한 앱을 설치합니다. 이후에는 시스템이 앱을 최신 상태로 유지합니다.', '{app}만'],
  'zh-cn': ['下载 KillerSetup', '适用于 Windows，已选中 {app}', 'Linux 版 KillerSetup', '仅 {app}，不含 KillerSetup', 'KillerSetup 会添加 Killer Tools 仓库并安装你选择的应用，之后由系统保持更新。', '仅 {app}'],
  zh: ['下載 KillerSetup', '適用於 Windows，已選取 {app}', 'Linux 版 KillerSetup', '僅 {app}，不含 KillerSetup', 'KillerSetup 會加入 Killer Tools 儲存庫並安裝你選擇的應用程式，之後由系統保持更新。', '僅 {app}'],
  bn: ['KillerSetup ডাউনলোড করুন', 'Windows-এর জন্য, {app} বাছাই করা আছে', 'Linux-এর জন্য KillerSetup', 'শুধু {app}, KillerSetup ছাড়া', 'KillerSetup, Killer Tools রিপোজিটরি যোগ করে এবং আপনার বাছাই করা অ্যাপগুলো ইনস্টল করে। এরপর আপনার সিস্টেমই সেগুলো হালনাগাদ রাখে।', 'শুধু {app}'],
  hi: ['KillerSetup डाउनलोड करें', 'Windows के लिए, {app} पहले से चुना हुआ', 'Linux के लिए KillerSetup', 'सिर्फ़ {app}, KillerSetup के बिना', 'KillerSetup, Killer Tools रिपॉज़िटरी जोड़ता है और आपके चुने हुए ऐप्स इंस्टॉल करता है। इसके बाद आपका सिस्टम उन्हें अपडेट रखता है।', 'सिर्फ़ {app}'],
  ar: ['تنزيل KillerSetup', 'لنظام Windows، مع تحديد {app}', 'KillerSetup لنظام Linux', '{app} فقط، من دون KillerSetup', 'يضيف KillerSetup مستودع Killer Tools ويثبّت التطبيقات التي تختارها، ثم يُبقيها نظامك محدّثة.', '{app} فقط'],
  he: ['הורדת KillerSetup', 'ל-Windows, כש-{app} מסומן', 'KillerSetup ל-Linux', 'רק {app}, בלי KillerSetup', 'KillerSetup מוסיף את המאגר של Killer Tools ומתקין את האפליקציות שבחרת. המערכת שומרת אותן מעודכנות.', 'רק {app}'],
  fa: ['دانلود KillerSetup', 'برای Windows، با {app} انتخاب‌شده', 'KillerSetup برای Linux', 'فقط {app}، بدون KillerSetup', 'KillerSetup مخزن Killer Tools را اضافه می‌کند و برنامه‌هایی را که انتخاب می‌کنید نصب می‌کند. سیستم شما آن‌ها را به‌روز نگه می‌دارد.', 'فقط {app}'],
  ur: ['KillerSetup ڈاؤن لوڈ کریں', 'Windows کے لیے، {app} پہلے سے منتخب', 'Linux کے لیے KillerSetup', 'صرف {app}، KillerSetup کے بغیر', 'KillerSetup، Killer Tools ریپازٹری شامل کرتا ہے اور آپ کی منتخب کردہ ایپس انسٹال کرتا ہے۔ پھر آپ کا سسٹم انہیں اپ ڈیٹ رکھتا ہے۔', 'صرف {app}']
  };
  /* Killendar names its Chinese locales zh-CN and zh-TW; the other sites use zh-cn and zh. */
  var alias = { 'zh-cn': 'zh-CN', zh: 'zh-TW' };
  function add(locale) {
    var into = I18N[locale] || I18N[alias[locale]];
    if (!into || !texts[locale]) return;
    /* On the MCP page the button offers KillerMCP, and there is no Linux tab. */
    var name = document.querySelector('.mcp-download') ? 'KillerMCP' : app;
    keys.forEach(function (key, i) { into[key] = texts[locale][i].replace('{app}', name); });
  }
  if (typeof I18N !== 'undefined') Object.keys(texts).forEach(add);
  /* KillerPDF loads some languages the first time they are picked. */
  var late = window.KPDF_LANG_FILES;
  if (late) {
    var load = late.load;
    late.load = function (lang, done) { load(lang, function () { add(lang); done(); }); };
  }
  /* The Linux button opens the Linux tab. */
  document.querySelectorAll('.kset-linux').forEach(function (link) {
    link.addEventListener('click', function (e) {
      var panel = document.querySelector(link.getAttribute('href')), tab = panel && document.getElementById(panel.getAttribute('aria-labelledby'));
      if (!tab) return;
      e.preventDefault();
      tab.click();
      (document.getElementById('features-title') || tab).scrollIntoView({ behavior: 'smooth' });
    });
  });
}());
