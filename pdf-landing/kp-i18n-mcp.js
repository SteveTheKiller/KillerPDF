// KillerMCP 2.0 on the MCP page, in every language. The English text is in mcp.html.
// Load after kp-i18n.js and before kp.js.
(function () {
  var keys = ["mcp_linux", "mcp_tool_11_title", "mcp_tool_11_body", "mcp_tool_12_title", "mcp_tool_12_body"];
  var texts = {
  "es": [
      "KillerMCP también funciona en Linux de 64 bits. Allí detecta KillerPDF cuando se instala desde su paquete .deb o .rpm. Firmar un PDF requiere Windows. <a href=\"https://killertools.net/mcp\">Descargas y configuración para Linux</a>",
      "Previsualizar y censurar",
      "Vea qué eliminaría una censura sin escribir ningún archivo y luego guarde la copia censurada como un PDF nuevo.",
      "Editar y firmar",
      "Reorganice las páginas, añada comentarios, marcadores y campos de formulario, o firme una copia nueva. KillerMCP le pide antes que apruebe cada firma."
  ],
  "fr": [
      "KillerMCP fonctionne aussi sous Linux 64 bits. Il y détecte KillerPDF quand celui-ci est installé à partir de son paquet .deb ou .rpm. La signature d'un PDF nécessite Windows. <a href=\"https://killertools.net/mcp\">Téléchargements et installation pour Linux</a>",
      "Aperçu et caviardage",
      "Voyez ce qu'un caviardage supprimerait sans écrire de fichier, puis enregistrez la copie caviardée comme nouveau PDF.",
      "Modifier et signer",
      "Réorganisez les pages, ajoutez des commentaires, des signets et des champs de formulaire, ou signez une nouvelle copie. KillerMCP vous demande d'abord d'approuver chaque signature."
  ],
  "de": [
      "KillerMCP läuft auch unter 64-Bit-Linux. Dort erkennt es KillerPDF, wenn KillerPDF aus seinem .deb- oder .rpm-Paket installiert ist. Das Signieren einer PDF benötigt Windows. <a href=\"https://killertools.net/mcp\">Linux-Downloads und Einrichtung</a>",
      "Vorschau und Schwärzen",
      "Sehen Sie, was eine Schwärzung entfernen würde, ohne eine Datei zu schreiben, und speichern Sie dann die geschwärzte Kopie als neue PDF.",
      "Bearbeiten und signieren",
      "Ordnen Sie Seiten neu an, fügen Sie Kommentare, Lesezeichen und Formularfelder hinzu oder signieren Sie eine neue Kopie. KillerMCP bittet Sie zuvor, jede Signatur zu genehmigen."
  ],
  "cs": [
      "KillerMCP funguje také na 64bitovém systému Linux. Najde tam KillerPDF, pokud je KillerPDF nainstalován z balíčku .deb nebo .rpm. Podepisování PDF vyžaduje Windows. <a href=\"https://killertools.net/mcp\">Stažení a nastavení pro Linux</a>",
      "Náhled a začernění",
      "Podívejte se, co by začernění odstranilo, aniž by se zapsal soubor, a pak uložte začerněnou kopii jako nový PDF.",
      "Úpravy a podepisování",
      "Měňte pořadí stránek, přidávejte komentáře, záložky a pole formuláře, nebo podepište novou kopii. KillerMCP vás nejdřív požádá o schválení každého podpisu."
  ],
  "tr": [
      "KillerMCP, 64 bit Linux'ta da çalışır. KillerPDF kendi .deb veya .rpm paketinden kurulduğunda, orada KillerPDF'yi algılar. PDF imzalamak Windows gerektirir. <a href=\"https://killertools.net/mcp\">Linux indirmeleri ve kurulum</a>",
      "Önizleme ve karartma",
      "Dosya yazmadan bir karartmanın neyi kaldıracağını görün, ardından karartılmış kopyayı yeni bir PDF olarak kaydedin.",
      "Düzenleme ve imzalama",
      "Sayfaları yeniden sıralayın, yorum, yer imi ve form alanı ekleyin ya da yeni bir kopyayı imzalayın. KillerMCP önce her imzayı onaylamanızı ister."
  ],
  "vi": [
      "KillerMCP cũng chạy trên Linux 64 bit. Trên đó, nó phát hiện KillerPDF khi KillerPDF được cài từ gói .deb hoặc .rpm của chính ứng dụng. Ký PDF cần Windows. <a href=\"https://killertools.net/mcp\">Tải xuống và thiết lập cho Linux</a>",
      "Xem trước và che",
      "Xem phần nào sẽ bị xóa khi che mà không ghi tệp, rồi lưu bản đã che thành PDF mới.",
      "Chỉnh sửa và ký",
      "Sắp xếp lại trang, thêm bình luận, dấu trang và trường biểu mẫu, hoặc ký một bản sao mới. KillerMCP sẽ yêu cầu bạn duyệt từng chữ ký trước."
  ],
  "ja": [
      "KillerMCP は 64 ビットの Linux でも動作します。Linux 上では、KillerPDF が .deb または .rpm パッケージからインストールされていれば、KillerMCP が KillerPDF を検出します。PDF への署名には Windows が必要です。<a href=\"https://killertools.net/mcp\">Linux 版のダウンロードとセットアップ</a>",
      "プレビューと墨消し",
      "ファイルを書き込まずに墨消しで何が削除されるかを確認し、墨消ししたコピーを新しい PDF として保存します。",
      "編集と署名",
      "ページの並べ替え、コメント、ブックマーク、フォーム フィールドの追加、新しいコピーへの署名ができます。KillerMCP は、署名のたびに先に承認を求めます。"
  ],
  "pl": [
      "KillerMCP działa także w 64-bitowym systemie Linux. Wykrywa tam KillerPDF, gdy KillerPDF jest zainstalowany z pakietu .deb lub .rpm. Podpisywanie pliku PDF wymaga systemu Windows. <a href=\"https://killertools.net/mcp\">Pobieranie i konfiguracja dla systemu Linux</a>",
      "Podgląd i zaczernianie",
      "Zobacz, co usunęłoby zaczernienie, bez zapisywania pliku, a potem zapisz zaczernioną kopię jako nowy PDF.",
      "Edycja i podpisywanie",
      "Zmieniaj kolejność stron, dodawaj komentarze, zakładki i pola formularza albo podpisz nową kopię. KillerMCP najpierw prosi o zatwierdzenie każdego podpisu."
  ],
  "bn": [
      "KillerMCP 64-বিট Linux-এও চলে। সেখানে KillerPDF যদি তার .deb বা .rpm প্যাকেজ থেকে ইনস্টল করা থাকে, তাহলে KillerMCP সেটি শনাক্ত করে। PDF-এ স্বাক্ষর করতে Windows লাগে। <a href=\"https://killertools.net/mcp\">Linux-এর ডাউনলোড ও সেটআপ</a>",
      "প্রিভিউ ও রিড্যাক্ট",
      "কোনো ফাইল না লিখে দেখুন রিড্যাকশন কী সরাবে, তারপর রিড্যাক্ট করা কপি নতুন PDF হিসেবে সংরক্ষণ করুন।",
      "সম্পাদনা ও স্বাক্ষর",
      "পৃষ্ঠা নতুন করে সাজান, মন্তব্য, বুকমার্ক ও ফর্ম ফিল্ড যোগ করুন, অথবা নতুন একটি কপিতে স্বাক্ষর করুন। KillerMCP আগে আপনাকে প্রতিটি স্বাক্ষর অনুমোদন করতে বলে।"
  ],
  "zh-cn": [
      "KillerMCP 也可以在 64 位 Linux 上运行。当 KillerPDF 通过其 .deb 或 .rpm 软件包安装时，KillerMCP 会在那里检测到它。为 PDF 签名需要 Windows。<a href=\"https://killertools.net/mcp\">Linux 下载与设置</a>",
      "预览并涂黑",
      "无需写入文件即可查看涂黑会移除什么，然后将涂黑后的副本保存为新的 PDF。",
      "编辑并签名",
      "重新排列页面，添加注释、书签和表单字段，或为新副本签名。KillerMCP 会先请您批准每个签名。"
  ],
  "zh": [
      "KillerMCP 也可以在 64 位元 Linux 上執行。當 KillerPDF 透過其 .deb 或 .rpm 套件安裝時，KillerMCP 會在那裡偵測到它。簽署 PDF 需要 Windows。<a href=\"https://killertools.net/mcp\">Linux 下載與設定</a>",
      "預覽並塗黑",
      "無需寫入檔案即可查看塗黑會移除什麼，然後將塗黑後的副本儲存為新的 PDF。",
      "編輯並簽署",
      "重新排列頁面，新增註解、書籤和表單欄位，或為新副本簽署。KillerMCP 會先請您核准每個簽名。"
  ],
  "hu": [
      "A KillerMCP 64 bites Linuxon is fut. Ott felismeri a KillerPDF-t, ha a KillerPDF a saját .deb vagy .rpm csomagjából van telepítve. PDF aláírásához Windows szükséges. <a href=\"https://killertools.net/mcp\">Linuxos letöltések és beállítás</a>",
      "Előnézet és kitakarás",
      "Nézze meg, mit távolítana el egy kitakarás, fájl írása nélkül, majd mentse a kitakart másolatot új PDF-ként.",
      "Szerkesztés és aláírás",
      "Rendezze át az oldalakat, adjon hozzá megjegyzéseket, könyvjelzőket és nyomtatványmezőket, vagy írjon alá egy új másolatot. A KillerMCP előbb kéri, hogy hagyja jóvá az egyes aláírásokat."
  ],
  "it": [
      "KillerMCP funziona anche su Linux a 64 bit. Lì rileva KillerPDF quando KillerPDF è installato dal suo pacchetto .deb o .rpm. Firmare un PDF richiede Windows. <a href=\"https://killertools.net/mcp\">Download e configurazione per Linux</a>",
      "Anteprima e oscuramento",
      "Guarda cosa rimuoverebbe un oscuramento senza scrivere alcun file, poi salva la copia oscurata come nuovo PDF.",
      "Modifica e firma",
      "Riorganizza le pagine, aggiungi commenti, segnalibri e campi modulo, oppure firma una nuova copia. KillerMCP ti chiede prima di approvare ogni firma."
  ],
  "ru": [
      "KillerMCP работает и в 64-разрядном Linux. Там он обнаруживает KillerPDF, если KillerPDF установлен из пакета .deb или .rpm. Для подписания PDF нужен Windows. <a href=\"https://killertools.net/mcp\">Загрузки и настройка для Linux</a>",
      "Просмотр и скрытие данных",
      "Посмотрите, что удалило бы скрытие, не записывая файл, а затем сохраните копию со скрытыми данными как новый PDF.",
      "Правка и подпись",
      "Переставляйте страницы, добавляйте комментарии, закладки и поля формы или подписывайте новую копию. Перед этим KillerMCP попросит вас подтвердить каждую подпись."
  ],
  "uk": [
      "KillerMCP працює також у 64-бітному Linux. Там він виявляє KillerPDF, якщо KillerPDF встановлено з пакета .deb або .rpm. Для підписання PDF потрібен Windows. <a href=\"https://killertools.net/mcp\">Завантаження та налаштування для Linux</a>",
      "Перегляд і приховування",
      "Подивіться, що видалило б приховування, не записуючи файл, а потім збережіть копію з прихованими даними як новий PDF.",
      "Редагування й підписання",
      "Змінюйте порядок сторінок, додавайте коментарі, закладки та поля форм або підпишіть нову копію. Перед цим KillerMCP попросить вас підтвердити кожен підпис."
  ],
  "nb": [
      "KillerMCP fungerer også på 64-bits Linux. Der finner det KillerPDF når KillerPDF er installert fra sin .deb- eller .rpm-pakke. Å signere en PDF krever Windows. <a href=\"https://killertools.net/mcp\">Linux-nedlastinger og oppsett</a>",
      "Forhåndsvis og sladd",
      "Se hva en sladding ville fjerne uten å skrive en fil, og lagre deretter den sladdede kopien som en ny PDF.",
      "Rediger og signer",
      "Omorganiser sider, legg til kommentarer, bokmerker og skjemafelt, eller signer en ny kopi. KillerMCP ber deg først godkjenne hver signatur."
  ],
  "pt": [
      "O KillerMCP também funciona no Linux de 64 bits. Lá ele detecta o KillerPDF quando o KillerPDF é instalado pelo seu pacote .deb ou .rpm. Assinar um PDF precisa do Windows. <a href=\"https://killertools.net/mcp\">Downloads e configuração para Linux</a>",
      "Visualizar e tarjar",
      "Veja o que uma tarja removeria sem gravar nenhum arquivo e depois salve a cópia tarjada como um novo PDF.",
      "Editar e assinar",
      "Reorganize as páginas, adicione comentários, marcadores e campos de formulário, ou assine uma nova cópia. O KillerMCP pede antes que você aprove cada assinatura."
  ],
  "kk": [
      "KillerMCP 64 биттік Linux жүйесінде де жұмыс істейді. KillerPDF өзінің .deb немесе .rpm пакетінен орнатылған кезде, KillerMCP оны сол жерде анықтайды. PDF файлына қол қою үшін Windows қажет. <a href=\"https://killertools.net/mcp\">Linux жүктеулері және баптау</a>",
      "Алдын ала қарау және жасыру",
      "Файл жазбай, жасыру нені алып тастайтынын қараңыз, содан кейін жасырылған көшірмені жаңа PDF ретінде сақтаңыз.",
      "Өңдеу және қол қою",
      "Беттердің ретін өзгертіңіз, түсініктемелер, бетбелгілер және пішін өрістерін қосыңыз немесе жаңа көшірмеге қол қойыңыз. KillerMCP алдымен әр қолтаңбаны бекітуді сұрайды."
  ],
  "sl": [
      "KillerMCP deluje tudi v 64-bitnem sistemu Linux. Tam zazna KillerPDF, če je KillerPDF nameščen iz svojega paketa .deb ali .rpm. Za podpisovanje PDF je potreben Windows. <a href=\"https://killertools.net/mcp\">Prenosi in nastavitev za Linux</a>",
      "Predogled in prekrivanje",
      "Oglejte si, kaj bi odstranilo prekrivanje, ne da bi zapisali datoteko, nato shranite prekrito kopijo kot nov PDF.",
      "Urejanje in podpisovanje",
      "Preuredite strani, dodajte komentarje, zaznamke in polja obrazca ali podpišite novo kopijo. KillerMCP vas najprej prosi, da odobrite vsak podpis."
  ],
  "sv": [
      "KillerMCP fungerar också på 64-bitars Linux. Där upptäcker det KillerPDF när KillerPDF är installerat från sitt .deb- eller .rpm-paket. Att signera en PDF kräver Windows. <a href=\"https://killertools.net/mcp\">Linux-nedladdningar och installation</a>",
      "Förhandsgranska och maskera",
      "Se vad en maskering skulle ta bort utan att skriva någon fil, och spara sedan den maskerade kopian som en ny PDF.",
      "Redigera och signera",
      "Ordna om sidor, lägg till kommentarer, bokmärken och formulärfält, eller signera en ny kopia. KillerMCP ber dig först godkänna varje signatur."
  ],
  "ko": [
      "KillerMCP는 64비트 Linux에서도 실행됩니다. 그곳에서는 KillerPDF가 .deb 또는 .rpm 패키지로 설치되어 있을 때 KillerPDF를 감지합니다. PDF에 서명하려면 Windows가 필요합니다. <a href=\"https://killertools.net/mcp\">Linux 다운로드 및 설정</a>",
      "미리 보기와 교정",
      "파일을 쓰지 않고 교정이 무엇을 제거할지 확인한 다음, 교정한 사본을 새 PDF로 저장합니다.",
      "편집과 서명",
      "페이지를 재배열하고, 댓글, 책갈피, 양식 필드를 추가하거나, 새 사본에 서명합니다. KillerMCP는 먼저 각 서명을 승인하도록 요청합니다."
  ]
  };
  Object.keys(texts).forEach(function (locale) {
    if (!I18N[locale]) return;
    keys.forEach(function (key, i) { I18N[locale][key] = texts[locale][i]; });
  });
}());
