/* Privacy section of the technical page (family copy, keep every site's file identical).
   Every app answers at technical#privacy. This file holds the wording all apps share; the app's own
   paragraph, priv_app, comes from privacy-app-i18n.js, which loads right before this file.
   Load both after the site's own i18n files. A site that loads a language later calls KILLER_PRIVACY.add(lang). */
(function () {
  'use strict';
  var KEYS = ['priv_h', 'priv_1', 'priv_2', 'priv_site'];
  var T = {
    es: ["Privacidad",
      "La aplicación no tiene cuentas, telemetría ni anuncios. Sus archivos permanecen en su dispositivo salvo que usted los envíe a algún sitio.",
      "La aplicación de escritorio busca actualizaciones en GitHub al iniciarse, salvo que lo desactive en la configuración, y al abrir Acerca de. Solo instala una si usted lo confirma.",
      "Este sitio web cuenta las visitas con su propio script. La aplicación no le envía nada."],
    fr: ["Confidentialité",
      "L'application n'a ni compte, ni télémétrie, ni publicité. Vos fichiers restent sur votre appareil, sauf si vous les envoyez quelque part.",
      "L'application de bureau cherche les mises à jour sur GitHub au démarrage, sauf si vous désactivez cette option dans les paramètres, et à l'ouverture de la fenêtre À propos. Elle n'en installe une qu'avec votre accord.",
      "Ce site web compte les visites avec son propre script. L'application ne lui envoie rien."],
    de: ["Datenschutz",
      "Die App hat kein Konto, keine Telemetrie und keine Werbung. Ihre Dateien bleiben auf Ihrem Gerät, solange Sie sie nicht selbst irgendwohin senden.",
      "Die Desktop-App sucht beim Start auf GitHub nach Updates, sofern Sie das nicht in den Einstellungen abschalten, und beim Öffnen von „Über“. Sie installiert ein Update nur, wenn Sie zustimmen.",
      "Diese Website zählt Besuche mit einem eigenen Skript. Die App sendet nichts dorthin."],
    it: ["Privacy",
      "L'app non ha account, telemetria né pubblicità. I tuoi file restano sul tuo dispositivo, a meno che non sia tu a inviarli da qualche parte.",
      "L'app desktop cerca gli aggiornamenti su GitHub all'avvio, a meno che non lo disattivi nelle impostazioni, e quando apri Informazioni. Ne installa uno solo se confermi.",
      "Questo sito web conta le visite con un proprio script. L'app non gli invia nulla."],
    pt: ["Privacidade",
      "O aplicativo não tem conta, telemetria nem anúncios. Seus arquivos ficam no seu dispositivo, a menos que você os envie para algum lugar.",
      "O aplicativo para computador procura atualizações no GitHub ao iniciar, a menos que você desative isso nas configurações, e ao abrir Sobre. Ele só instala uma se você confirmar.",
      "Este site conta as visitas com um script próprio. O aplicativo não envia nada para ele."],
    nb: ["Personvern",
      "Appen har ingen konto, telemetri eller reklame. Filene dine blir på enheten din med mindre du sender dem et sted.",
      "Skrivebordsappen ser etter oppdateringer på GitHub ved oppstart, med mindre du slår det av i innstillingene, og når du åpner Om. Den installerer bare en oppdatering hvis du sier ja.",
      "Dette nettstedet teller besøk med sitt eget skript. Appen sender ingenting dit."],
    sv: ["Integritet",
      "Appen har inget konto, ingen telemetri och ingen reklam. Dina filer stannar på din enhet om du inte själv skickar dem någonstans.",
      "Skrivbordsappen söker efter uppdateringar på GitHub vid start, om du inte stänger av det i inställningarna, och när du öppnar Om. Den installerar bara en uppdatering om du säger ja.",
      "Den här webbplatsen räknar besök med ett eget skript. Appen skickar ingenting dit."],
    pl: ["Prywatność",
      "Aplikacja nie ma kont, telemetrii ani reklam. Twoje pliki pozostają na Twoim urządzeniu, chyba że sam je gdzieś wyślesz.",
      "Aplikacja na komputer sprawdza aktualizacje na GitHubie przy uruchomieniu, o ile nie wyłączysz tego w ustawieniach, oraz po otwarciu okna O programie. Instaluje aktualizację tylko za Twoją zgodą.",
      "Ta witryna liczy odwiedziny własnym skryptem. Aplikacja niczego tam nie wysyła."],
    cs: ["Soukromí",
      "Aplikace nemá žádný účet, telemetrii ani reklamy. Vaše soubory zůstávají ve vašem zařízení, pokud je sami někam neodešlete.",
      "Aplikace pro počítač hledá aktualizace na GitHubu při spuštění, pokud to v nastavení nevypnete, a při otevření okna O aplikaci. Aktualizaci nainstaluje jen s vaším souhlasem.",
      "Tento web počítá návštěvy vlastním skriptem. Aplikace mu nic neposílá."],
    hu: ["Adatvédelem",
      "Az alkalmazásban nincs fiók, telemetria vagy hirdetés. A fájljai az eszközén maradnak, hacsak Ön el nem küldi őket valahová.",
      "Az asztali alkalmazás indításkor a GitHubon keres frissítést, hacsak ezt ki nem kapcsolja a beállításokban, valamint a Névjegy megnyitásakor. Csak az Ön jóváhagyásával telepít frissítést.",
      "Ez a webhely saját szkripttel számolja a látogatásokat. Az alkalmazás semmit sem küld neki."],
    sl: ["Zasebnost",
      "Aplikacija nima računa, telemetrije ali oglasov. Vaše datoteke ostanejo v vaši napravi, razen če jih sami kam pošljete.",
      "Namizna aplikacija ob zagonu preveri posodobitve na GitHubu, razen če to izklopite v nastavitvah, in ob odprtju okna O programu. Posodobitev namesti le, če jo potrdite.",
      "To spletno mesto šteje obiske z lastnim skriptom. Aplikacija mu ne pošilja ničesar."],
    tr: ["Gizlilik",
      "Uygulamada hesap, telemetri veya reklam yoktur. Siz bir yere göndermediğiniz sürece dosyalarınız cihazınızda kalır.",
      "Masaüstü uygulaması, ayarlardan kapatmadığınız sürece başlangıçta ve Hakkında'yı açtığınızda GitHub'da güncelleme arar. Güncellemeyi yalnızca siz onaylarsanız yükler.",
      "Bu web sitesi ziyaretleri kendi betiğiyle sayar. Uygulama oraya hiçbir şey göndermez."],
    ru: ["Конфиденциальность",
      "В приложении нет учётных записей, телеметрии и рекламы. Ваши файлы остаются на вашем устройстве, если вы сами их куда-нибудь не отправите.",
      "Настольное приложение проверяет обновления на GitHub при запуске, если вы не отключите это в настройках, и при открытии окна «О программе». Обновление устанавливается только с вашего согласия.",
      "Этот сайт считает посещения собственным скриптом. Приложение ничего ему не отправляет."],
    uk: ["Конфіденційність",
      "У застосунку немає облікових записів, телеметрії та реклами. Ваші файли залишаються на вашому пристрої, якщо ви самі їх кудись не надішлете.",
      "Настільний застосунок перевіряє оновлення на GitHub під час запуску, якщо ви не вимкнете це в налаштуваннях, і під час відкриття вікна «Про програму». Оновлення встановлюється лише за вашою згодою.",
      "Цей сайт рахує відвідування власним скриптом. Застосунок нічого йому не надсилає."],
    kk: ["Құпиялық",
      "Қолданбада тіркелгі, телеметрия және жарнама жоқ. Файлдарыңызды өзіңіз бір жерге жібермесеңіз, олар құрылғыңызда қалады.",
      "Компьютерге арналған қолданба іске қосылғанда, оны параметрлерден өшірмесеңіз, және «Бағдарлама туралы» терезесін ашқанда GitHub-тан жаңартуларды тексереді. Жаңартуды тек сіз келіскенде ғана орнатады.",
      "Бұл сайт кірулерді өз скриптімен санайды. Қолданба оған ештеңе жібермейді."],
    vi: ["Quyền riêng tư",
      "Ứng dụng không có tài khoản, không đo từ xa và không có quảng cáo. Tệp của bạn nằm lại trên thiết bị của bạn, trừ khi bạn tự gửi chúng đi đâu đó.",
      "Ứng dụng máy tính kiểm tra bản cập nhật trên GitHub khi khởi động, trừ khi bạn tắt tính năng này trong phần cài đặt, và khi bạn mở mục Giới thiệu. Ứng dụng chỉ cài bản cập nhật khi bạn đồng ý.",
      "Trang web này đếm lượt truy cập bằng tập lệnh riêng. Ứng dụng không gửi gì đến đó."],
    id: ["Privasi",
      "Aplikasi ini tidak memiliki akun, telemetri, atau iklan. File Anda tetap berada di perangkat Anda kecuali Anda sendiri yang mengirimkannya.",
      "Aplikasi desktop memeriksa pembaruan di GitHub saat dimulai, kecuali Anda mematikannya di pengaturan, dan saat Anda membuka Tentang. Pembaruan hanya dipasang jika Anda menyetujuinya.",
      "Situs web ini menghitung kunjungan dengan skripnya sendiri. Aplikasi tidak mengirim apa pun ke sana."],
    ja: ["プライバシー",
      "このアプリにはアカウントもテレメトリも広告もありません。ご自身でどこかに送信しない限り、ファイルはお使いのデバイスに残ります。",
      "デスクトップ版は、設定でオフにしない限り起動時に、また「バージョン情報」を開いたときに、GitHub で更新を確認します。更新は、同意した場合にのみインストールされます。",
      "このウェブサイトは独自のスクリプトで訪問数を数えています。アプリからは何も送信されません。"],
    ko: ["개인 정보 보호",
      "이 앱에는 계정, 원격 분석, 광고가 없습니다. 직접 어딘가로 보내지 않는 한 파일은 기기에 그대로 남습니다.",
      "데스크톱 앱은 설정에서 끄지 않는 한 시작할 때, 그리고 정보 창을 열 때 GitHub에서 업데이트를 확인합니다. 동의한 경우에만 업데이트를 설치합니다.",
      "이 웹사이트는 자체 스크립트로 방문 수를 셉니다. 앱은 이곳으로 아무것도 보내지 않습니다."],
    zh: ["隐私",
      "本应用没有账户、遥测或广告。除非您自己发送到别处，否则文件始终保留在您的设备上。",
      "桌面版会在启动时（除非您在设置中关闭）以及您打开“关于”时，在 GitHub 上检查更新。只有经您同意才会安装更新。",
      "本网站使用自己的脚本统计访问量。应用不会向其发送任何内容。"],
    zht: ["隱私",
      "本應用程式沒有帳戶、遙測或廣告。除非您自己傳送到別處，否則檔案會一直留在您的裝置上。",
      "桌面版會在啟動時（除非您在設定中關閉）以及您開啟「關於」時，在 GitHub 上檢查更新。只有經您同意才會安裝更新。",
      "本網站使用自己的指令碼統計造訪次數。應用程式不會傳送任何內容給它。"],
    bn: ["গোপনীয়তা",
      "অ্যাপটিতে কোনো অ্যাকাউন্ট, টেলিমেট্রি বা বিজ্ঞাপন নেই। আপনি নিজে কোথাও না পাঠালে আপনার ফাইল আপনার ডিভাইসেই থাকে।",
      "ডেস্কটপ অ্যাপটি চালু হওয়ার সময়, সেটিংসে বন্ধ না করলে, এবং আপনি সম্পর্কে খুললে GitHub-এ আপডেট খোঁজে। আপনি সম্মতি দিলে তবেই এটি আপডেট ইনস্টল করে।",
      "এই ওয়েবসাইট নিজস্ব স্ক্রিপ্ট দিয়ে ভিজিট গোনে। অ্যাপটি সেখানে কিছুই পাঠায় না।"],
    hi: ["गोपनीयता",
      "ऐप में कोई खाता, टेलीमेट्री या विज्ञापन नहीं है। जब तक आप ख़ुद कहीं न भेजें, आपकी फ़ाइलें आपके डिवाइस पर ही रहती हैं।",
      "डेस्कटॉप ऐप शुरू होने पर, जब तक आप इसे सेटिंग्स में बंद न करें, और परिचय खोलने पर GitHub पर अपडेट जाँचता है। वह अपडेट तभी इंस्टॉल करता है जब आप हाँ कहें।",
      "यह वेबसाइट अपनी स्क्रिप्ट से विज़िट गिनती है। ऐप वहाँ कुछ नहीं भेजता।"],
    ar: ["الخصوصية",
      "لا يتضمن التطبيق حسابات أو جمع بيانات الاستخدام أو إعلانات. تبقى ملفاتك على جهازك ما لم ترسلها أنت إلى مكان ما.",
      "يبحث تطبيق سطح المكتب عن التحديثات على GitHub عند بدء التشغيل، ما لم توقف ذلك من الإعدادات، وعند فتح نافذة حول. ولا يثبّت أي تحديث إلا بموافقتك.",
      "يحصي هذا الموقع الزيارات بنص برمجي خاص به. ولا يرسل التطبيق إليه شيئًا."],
    he: ["פרטיות",
      "באפליקציה אין חשבון, טלמטריה או פרסומות. הקבצים שלך נשארים במכשיר שלך, אלא אם שלחת אותם למקום כלשהו.",
      "אפליקציית שולחן העבודה בודקת אם יש עדכונים ב-GitHub בהפעלה, אלא אם כיבית זאת בהגדרות, וכן בפתיחת החלון אודות. היא מתקינה עדכון רק באישורך.",
      "אתר זה סופר ביקורים באמצעות סקריפט משלו. האפליקציה אינה שולחת אליו דבר."],
    fa: ["حریم خصوصی",
      "این برنامه حساب کاربری، دورسنجی یا تبلیغات ندارد. فایل‌های شما روی دستگاهتان می‌مانند، مگر اینکه خودتان آن‌ها را جایی بفرستید.",
      "برنامهٔ رومیزی هنگام شروع، مگر اینکه آن را در تنظیمات خاموش کنید، و هنگام باز کردن درباره، به‌روزرسانی‌ها را در GitHub بررسی می‌کند. به‌روزرسانی فقط با موافقت شما نصب می‌شود.",
      "این وب‌سایت بازدیدها را با اسکریپت خودش می‌شمارد. برنامه چیزی به آن نمی‌فرستد."],
    ur: ["رازداری",
      "ایپ میں کوئی اکاؤنٹ، ٹیلی میٹری یا اشتہار نہیں ہے۔ جب تک آپ خود کہیں نہ بھیجیں، آپ کی فائلیں آپ کے آلے پر ہی رہتی ہیں۔",
      "ڈیسک ٹاپ ایپ شروع ہوتے وقت، جب تک آپ اسے ترتیبات میں بند نہ کریں، اور تعارف کھولنے پر GitHub پر اپ ڈیٹس دیکھتی ہے۔ وہ اپ ڈیٹ صرف آپ کی اجازت سے انسٹال کرتی ہے۔",
      "یہ ویب سائٹ اپنی اسکرپٹ سے وزٹ گنتی ہے۔ ایپ وہاں کچھ نہیں بھیجتی۔"]
  };

  /* The sites disagree on the Chinese codes: plain zh is Traditional where zh-cn exists. */
  function pick(table, lang) {
    var code = lang.toLowerCase();
    if (code === 'zh-cn') return table.zh;
    if (code === 'zh-tw' || code === 'zh') return table.zht;
    return table[code];
  }
  function add(lang) {
    var strings = window.I18N && window.I18N[lang], texts = pick(T, lang);
    if (!strings || !texts) return;
    KEYS.forEach(function (key, i) { strings[key] = texts[i]; });
    var own = pick(window.KILLER_PRIVACY_APP || {}, lang);
    if (own) strings.priv_app = own;
  }
  window.KILLER_PRIVACY = { add: add, languages: Object.keys(T) };
  Object.keys(window.I18N || {}).forEach(add);
})();
