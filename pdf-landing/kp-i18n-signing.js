// 2.0.2's texts in every language: signing on the page, certifying and locking, the name on comments, the tool a PDF
// opens with, and why a redaction asks to replace a page with an image.
// The English text is in help.html, technical.html and index.html.
// Arabic, Hebrew, Persian, Urdu, Hindi and Indonesian arrive in their own files the first time they are
// picked (kp-i18n-load.js), so their strings are added right after that file loads, not before.
(function () {
  var keys = ["ph202_sign_visible", "ph202_sign_look", "ph202_sign_kind", "ph202_comment_name", "ph202_verify_lock",
    "ph202_sign_place", "pt202_sign_h", "pt202_sign_1", "pt202_sign_2", "pt202_comment_name"];
  var texts = {
  "es": [
    "Marque <b>Mostrar una firma visible</b> y la página muestra la firma tal como quedará. Arrástrela a su sitio, o arrastre una esquina para cambiar su tamaño. Las teclas de flecha la mueven, y <code>Shift</code> con una flecha cambia su tamaño. <b>Posición</b> la coloca en una esquina de la página. La firma criptográfica es la misma con ella o sin ella.",
    "<b>Texto de la firma</b> pone el nombre del firmante, la fecha, el motivo y el lugar. <b>Firma manuscrita</b> coloca dentro una firma que haya guardado en la aplicación. <b>Guardar aspecto</b> conserva el texto, el tamaño y la firma manuscrita para la próxima vez.",
    "<b>Tipo de firma</b> también puede certificar el PDF y fijar qué se puede cambiar después: nada, rellenar formularios y firmar, o además comentar. La certificación tiene que ser la primera firma, y después otros solo pueden firmar en un campo de firma vacío que el PDF ya tenga. En una firma normal, <b>Bloquear el documento después de firmar</b> no permite ningún cambio ni otra firma después de la suya.",
    "<b>Nombre en los comentarios nuevos</b>, en <b>Configuración de la aplicación</b>, cambia el autor de los comentarios y respuestas nuevos por otro nombre, o los deja sin autor. Los comentarios que ya existen conservan el suyo. En Android, los comentarios no tienen autor hasta que usted indique un nombre.",
    "<b>Íntegra, el certificado no es de confianza</b> significa que el PDF sigue coincidiendo con su firma, pero nada avala el certificado del firmante. <b>Bloqueo roto, modificado después de firmar</b> significa que el PDF se cambió aunque una firma lo había bloqueado.",
    "Certifique o bloquee un PDF, y arrastre una firma visible a su sitio en la página.",
    "Firmar, certificar y bloquear",
    "Una firma de certificación escribe un permiso DocMDP, y una firma normal que bloquea el documento escribe un bloqueo que abarca todos los campos. KillerPDF lee ambos antes de firmar y explica por qué un PDF no admite una firma. En la línea de comandos, <code>--certify</code> acepta <code>none</code>, <code>forms</code> o <code>comments</code>, y <code>--lock</code> bloquea el documento.",
    "La firma visible que aparece en la página y la del archivo salen del mismo código de dibujo. El texto en árabe, persa, urdu, hindi y bengalí se inserta como imagen, así que no se puede seleccionar. Los aspectos guardados están en <code>signature-looks.json</code>, junto a las firmas guardadas. Al firmar desde la línea de comandos no hay firma manuscrita ni aspectos guardados.",
    "Un comentario nuevo solo lleva autor cuando hay un nombre que escribir. Si se elige no poner autor, la anotación no tiene esa entrada. La línea de comandos lo escribe solo con <code>--author</code>."
  ],
  "fr": [
    "Cochez <b>Afficher une signature visible</b> et la page montre la signature telle qu'elle sera. Faites-la glisser à sa place, ou tirez un coin pour la redimensionner. Les touches fléchées la déplacent, et <code>Shift</code> avec une touche fléchée la redimensionne. <b>Position</b> la place dans un coin de la page. La signature cryptographique est la même avec ou sans elle.",
    "<b>Texte de la signature</b> indique le nom du signataire, la date, le motif et le lieu. <b>Signature manuscrite</b> y place une signature que vous avez enregistrée dans l'application. <b>Enregistrer l'apparence</b> conserve le texte, la taille et la signature manuscrite pour la prochaine fois.",
    "<b>Type de signature</b> permet aussi de certifier le PDF et de fixer ce qui peut encore changer : rien, le remplissage des formulaires et la signature, ou les commentaires en plus. La certification doit être la première signature, et ensuite les autres ne peuvent signer que dans un champ de signature vide déjà présent dans le PDF. Pour une signature ordinaire, <b>Verrouiller le document après la signature</b> n'autorise plus aucune modification ni aucune signature après la vôtre.",
    "<b>Nom sur les nouveaux commentaires</b>, dans <b>Paramètres de l'application</b>, remplace l'auteur des nouveaux commentaires et réponses par un autre nom, ou n'indique aucun auteur. Les commentaires déjà présents gardent le leur. Sur Android, les commentaires n'ont pas d'auteur tant que vous n'avez pas défini de nom.",
    "<b>Intacte, certificat non approuvé</b> signifie que le PDF correspond toujours à sa signature, mais que rien ne garantit le certificat du signataire. <b>Verrouillage rompu, modifié après la signature</b> signifie que le PDF a été modifié alors qu'une signature l'avait verrouillé.",
    "Certifiez ou verrouillez un PDF, et faites glisser une signature visible à sa place sur la page.",
    "Signer, certifier et verrouiller",
    "Une signature de certification écrit une autorisation DocMDP, et une signature ordinaire qui verrouille le document écrit un verrou sur tous les champs. KillerPDF lit les deux avant de signer et explique pourquoi un PDF ne peut pas recevoir de signature. En ligne de commande, <code>--certify</code> accepte <code>none</code>, <code>forms</code> ou <code>comments</code>, et <code>--lock</code> verrouille le document.",
    "La signature visible affichée sur la page et celle du fichier viennent du même code de dessin. Le texte en arabe, persan, ourdou, hindi et bengali est inséré sous forme d'image, il ne peut donc pas être sélectionné. Les apparences enregistrées se trouvent dans <code>signature-looks.json</code>, à côté des signatures enregistrées. La signature en ligne de commande n'offre ni signature manuscrite ni apparence enregistrée.",
    "Un nouveau commentaire n'a un auteur que s'il y a un nom à écrire. Si vous choisissez de ne pas indiquer d'auteur, l'annotation n'a pas cette entrée. La ligne de commande ne l'écrit qu'avec <code>--author</code>."
  ],
  "de": [
    "Haken Sie <b>Sichtbare Signatur anzeigen</b> an, und die Seite zeigt die Signatur so, wie sie aussehen wird. Ziehen Sie sie an ihren Platz oder ziehen Sie an einer Ecke, um die Größe zu ändern. Die Pfeiltasten verschieben sie, <code>Shift</code> mit einer Pfeiltaste ändert die Größe. <b>Position</b> setzt sie in eine Ecke der Seite. Die kryptografische Signatur ist mit und ohne sie dieselbe.",
    "<b>Signaturtext</b> trägt den Namen des Unterzeichners, das Datum, den Grund und den Ort ein. <b>Handschriftliche Unterschrift</b> setzt eine Unterschrift hinein, die Sie in der App gespeichert haben. <b>Aussehen speichern</b> behält Text, Größe und handschriftliche Unterschrift für das nächste Mal.",
    "<b>Art der Signatur</b> kann die PDF auch zertifizieren und festlegen, was sich noch ändern darf: nichts, das Ausfüllen von Formularen und Signieren oder zusätzlich Kommentare. Die Zertifizierung muss die erste Signatur sein, und danach können andere nur in einem leeren Signaturfeld signieren, das die PDF schon hat. Bei einer normalen Signatur lässt <b>Dokument nach dem Signieren sperren</b> keine Änderung und keine weitere Signatur nach Ihrer zu.",
    "<b>Name bei neuen Kommentaren</b> in den <b>App-Einstellungen</b> setzt bei neuen Kommentaren und Antworten einen anderen Namen als Autor ein oder lässt den Autor weg. Vorhandene Kommentare behalten ihren. Unter Android haben Kommentare keinen Autor, bis Sie einen Namen festlegen.",
    "<b>Unversehrt, Zertifikat nicht vertrauenswürdig</b> heißt, dass die PDF noch zu ihrer Signatur passt, aber nichts für das Zertifikat des Unterzeichners bürgt. <b>Sperre verletzt, nach dem Signieren geändert</b> heißt, dass die PDF geändert wurde, obwohl eine Signatur sie gesperrt hatte.",
    "Zertifizieren oder sperren Sie eine PDF, und ziehen Sie eine sichtbare Signatur an ihren Platz auf der Seite.",
    "Signieren, Zertifizieren und Sperren",
    "Eine zertifizierende Signatur schreibt eine DocMDP-Berechtigung, und eine normale Signatur, die das Dokument sperrt, schreibt eine Sperre für alle Felder. KillerPDF liest beides vor dem Signieren und sagt, warum eine PDF keine Signatur annimmt. In der Befehlszeile nimmt <code>--certify</code> die Werte <code>none</code>, <code>forms</code> oder <code>comments</code>, und <code>--lock</code> sperrt das Dokument.",
    "Die sichtbare Signatur auf der Seite und die in der Datei stammen aus demselben Zeichencode. Text auf Arabisch, Persisch, Urdu, Hindi und Bengalisch wird als Bild eingefügt und lässt sich daher nicht markieren. Gespeicherte Aussehen liegen in <code>signature-looks.json</code> neben den gespeicherten Unterschriften. Beim Signieren über die Befehlszeile gibt es weder eine handschriftliche Unterschrift noch gespeicherte Aussehen.",
    "Ein neuer Kommentar bekommt nur dann einen Autor, wenn es einen Namen zu schreiben gibt. Ohne Autor fehlt dieser Eintrag in der Anmerkung ganz. Die Befehlszeile schreibt ihn nur mit <code>--author</code>."
  ],
  "it": [
    "Seleziona <b>Visualizza firma visibile</b> e la pagina mostra la firma come apparirà. Trascinala al suo posto, oppure trascina un angolo per ridimensionarla. I tasti freccia la spostano, e <code>Shift</code> con un tasto freccia la ridimensiona. <b>Posizione</b> la mette in un angolo della pagina. La firma crittografica è la stessa con o senza di essa.",
    "<b>Testo firma</b> inserisce il nome del firmatario, la data, il motivo e il luogo. <b>Firma autografa</b> vi inserisce una firma che hai salvato nell'app. <b>Salva aspetto</b> conserva il testo, le dimensioni e la firma autografa per la prossima volta.",
    "<b>Tipo di firma</b> può anche certificare il PDF e stabilire che cosa si può ancora modificare: nulla, la compilazione dei moduli e la firma, oppure anche i commenti. La certificazione deve essere la prima firma, e dopo gli altri possono firmare solo in un campo firma vuoto già presente nel PDF. Con una firma normale, <b>Blocca il documento dopo la firma</b> non consente alcuna modifica né altre firme dopo la tua.",
    "<b>Nome sui nuovi commenti</b>, in <b>Impostazioni app</b>, sostituisce l'autore dei nuovi commenti e delle risposte con un altro nome, oppure lo omette. I commenti già presenti mantengono il loro. Su Android i commenti non hanno autore finché non imposti un nome.",
    "<b>Integra, certificato non attendibile</b> significa che il PDF corrisponde ancora alla sua firma, ma nulla garantisce il certificato del firmatario. <b>Blocco violato, modificato dopo la firma</b> significa che il PDF è stato modificato anche se una firma lo aveva bloccato.",
    "Certifica o blocca un PDF, e trascina una firma visibile al suo posto sulla pagina.",
    "Firmare, certificare e bloccare",
    "Una firma di certificazione scrive un'autorizzazione DocMDP, e una firma normale che blocca il documento scrive un blocco su tutti i campi. KillerPDF li legge entrambi prima di firmare e spiega perché un PDF non può ricevere una firma. Dalla riga di comando, <code>--certify</code> accetta <code>none</code>, <code>forms</code> o <code>comments</code>, e <code>--lock</code> blocca il documento.",
    "La firma visibile sulla pagina e quella nel file provengono dallo stesso codice di disegno. Il testo in arabo, persiano, urdu, hindi e bengalese viene inserito come immagine, quindi non si può selezionare. Gli aspetti salvati si trovano in <code>signature-looks.json</code>, accanto alle firme salvate. La firma dalla riga di comando non prevede firma autografa né aspetti salvati.",
    "Un nuovo commento ha un autore solo quando c'è un nome da scrivere. Se scegli di non indicare l'autore, l'annotazione non contiene quella voce. La riga di comando lo scrive solo con <code>--author</code>."
  ],
  "pt": [
    "Marque <b>Mostrar uma assinatura visível</b> e a página mostra a assinatura como ela vai ficar. Arraste-a para o lugar, ou arraste um canto para redimensioná-la. As teclas de seta a movem, e <code>Shift</code> com uma seta a redimensiona. <b>Posição</b> a coloca em um canto da página. A assinatura criptográfica é a mesma com ou sem ela.",
    "<b>Texto da assinatura</b> traz o nome do signatário, a data, o motivo e o local. <b>Assinatura manuscrita</b> coloca nela uma assinatura que você salvou no aplicativo. <b>Salvar aparência</b> guarda o texto, o tamanho e a assinatura manuscrita para a próxima vez.",
    "<b>Tipo de assinatura</b> também pode certificar o PDF e definir o que ainda pode mudar: nada, preencher formulários e assinar, ou também comentar. A certificação precisa ser a primeira assinatura e, depois dela, outras pessoas só podem assinar em um campo de assinatura vazio que o PDF já tenha. Em uma assinatura comum, <b>Bloquear o documento depois de assinar</b> não permite nenhuma alteração nem outra assinatura depois da sua.",
    "<b>Nome nos novos comentários</b>, em <b>Configurações do aplicativo</b>, troca o autor dos novos comentários e respostas por outro nome, ou os deixa sem autor. Os comentários que já existem mantêm o deles. No Android, os comentários não têm autor até você definir um nome.",
    "<b>Íntegra, certificado não confiável</b> significa que o PDF ainda corresponde à assinatura, mas nada garante o certificado do signatário. <b>Bloqueio violado, alterado depois da assinatura</b> significa que o PDF foi alterado mesmo com uma assinatura que o bloqueava.",
    "Certifique ou bloqueie um PDF, e arraste uma assinatura visível para o lugar na página.",
    "Assinar, certificar e bloquear",
    "Uma assinatura de certificação grava uma permissão DocMDP, e uma assinatura comum que bloqueia o documento grava um bloqueio sobre todos os campos. O KillerPDF lê os dois antes de assinar e explica por que um PDF não aceita uma assinatura. Na linha de comando, <code>--certify</code> aceita <code>none</code>, <code>forms</code> ou <code>comments</code>, e <code>--lock</code> bloqueia o documento.",
    "A assinatura visível na página e a do arquivo vêm do mesmo código de desenho. Texto em árabe, persa, urdu, híndi e bengali entra como imagem, portanto não pode ser selecionado. As aparências salvas ficam em <code>signature-looks.json</code>, ao lado das assinaturas salvas. A assinatura pela linha de comando não tem assinatura manuscrita nem aparências salvas.",
    "Um novo comentário só recebe autor quando há um nome para gravar. Se você escolher não indicar autor, a anotação fica sem essa entrada. A linha de comando só o grava com <code>--author</code>."
  ],
  "pl": [
    "Zaznacz <b>Pokaż widoczny podpis</b>, a strona pokaże podpis tak, jak będzie wyglądał. Przeciągnij go na miejsce albo przeciągnij róg, aby zmienić rozmiar. Klawisze strzałek go przesuwają, a <code>Shift</code> ze strzałką zmienia rozmiar. <b>Pozycja</b> umieszcza go w rogu strony. Podpis kryptograficzny jest taki sam z nim i bez niego.",
    "<b>Tekst podpisu</b> zawiera nazwisko podpisującego, datę, powód i miejsce. <b>Podpis odręczny</b> umieszcza w nim podpis zapisany wcześniej w aplikacji. <b>Zapisz wygląd</b> zachowuje tekst, rozmiar i podpis odręczny na następny raz.",
    "<b>Rodzaj podpisu</b> pozwala też certyfikować plik PDF i określić, co można jeszcze zmienić: nic, wypełnianie formularzy i podpisywanie albo również komentarze. Certyfikacja musi być pierwszym podpisem, a potem inni mogą podpisać tylko w pustym polu podpisu, które plik PDF już ma. Przy zwykłym podpisie <b>Zablokuj dokument po podpisaniu</b> nie pozwala na żadną zmianę ani na kolejny podpis po Twoim.",
    "<b>Nazwa przy nowych komentarzach</b> w oknie <b>Ustawienia aplikacji</b> zmienia autora nowych komentarzy i odpowiedzi na inną nazwę albo pomija autora. Istniejące komentarze zachowują swojego. W Androidzie komentarze nie mają autora, dopóki nie ustawisz nazwy.",
    "<b>Nienaruszony, certyfikat niezaufany</b> oznacza, że plik PDF nadal zgadza się ze swoim podpisem, ale nic nie poświadcza certyfikatu podpisującego. <b>Blokada naruszona, zmieniony po podpisaniu</b> oznacza, że plik PDF zmieniono, choć podpis go zablokował.",
    "Certyfikuj lub zablokuj plik PDF i przeciągnij widoczny podpis na miejsce na stronie.",
    "Podpisywanie, certyfikowanie i blokowanie",
    "Podpis certyfikujący zapisuje uprawnienie DocMDP, a zwykły podpis blokujący dokument zapisuje blokadę wszystkich pól. KillerPDF odczytuje jedno i drugie przed podpisaniem i mówi, dlaczego plik PDF nie może przyjąć podpisu. W wierszu poleceń <code>--certify</code> przyjmuje <code>none</code>, <code>forms</code> lub <code>comments</code>, a <code>--lock</code> blokuje dokument.",
    "Widoczny podpis na stronie i ten w pliku rysuje ten sam kod. Tekst arabski, perski, urdu, hindi i bengalski jest wstawiany jako obraz, więc nie można go zaznaczyć. Zapisane wyglądy są w pliku <code>signature-looks.json</code> obok zapisanych podpisów. Podpisywanie z wiersza poleceń nie ma podpisu odręcznego ani zapisanych wyglądów.",
    "Nowy komentarz ma autora tylko wtedy, gdy jest nazwa do zapisania. Jeśli wybierzesz brak autora, adnotacja nie zawiera tego wpisu. Wiersz poleceń zapisuje go tylko z <code>--author</code>."
  ],
  "cs": [
    "Zaškrtněte <b>Zobrazit viditelný podpis</b> a stránka ukáže podpis tak, jak bude vypadat. Přetáhněte ho na místo nebo tažením za roh změňte jeho velikost. Klávesy se šipkami ho posouvají a <code>Shift</code> se šipkou mění velikost. <b>Poloha</b> ho umístí do rohu stránky. Kryptografický podpis je s ním i bez něj stejný.",
    "<b>Text podpisu</b> doplní jméno podepisujícího, datum, důvod a místo. <b>Vlastnoruční podpis</b> do něj vloží podpis, který jste si v aplikaci uložili. <b>Uložit vzhled</b> uchová text, velikost a vlastnoruční podpis pro příště.",
    "<b>Druh podpisu</b> umí PDF také certifikovat a určit, co se ještě smí změnit: nic, vyplňování formulářů a podepisování, nebo i komentáře. Certifikace musí být prvním podpisem a poté mohou ostatní podepsat jen v prázdném poli podpisu, které PDF už má. U běžného podpisu volba <b>Po podpisu dokument uzamknout</b> nedovolí žádnou změnu ani další podpis po vašem.",
    "<b>Jméno u nových komentářů</b> v okně <b>Nastavení aplikace</b> změní autora nových komentářů a odpovědí na jiné jméno, nebo autora vynechá. Stávající komentáře si svého ponechají. V Androidu nemají komentáře autora, dokud nenastavíte jméno.",
    "<b>Neporušený, certifikát není důvěryhodný</b> znamená, že PDF stále odpovídá svému podpisu, ale za certifikát podepisujícího nikdo neručí. <b>Uzamčení porušeno, změněno po podpisu</b> znamená, že PDF bylo změněno, i když ho podpis uzamkl.",
    "Certifikujte nebo uzamkněte PDF a přetáhněte viditelný podpis na místo na stránce.",
    "Podepisování, certifikace a uzamčení",
    "Certifikační podpis zapíše oprávnění DocMDP a běžný podpis, který dokument uzamyká, zapíše zámek všech polí. KillerPDF obojí před podepsáním přečte a řekne, proč PDF podpis přijmout nemůže. Na příkazovém řádku přijímá <code>--certify</code> hodnoty <code>none</code>, <code>forms</code> nebo <code>comments</code> a <code>--lock</code> dokument uzamkne.",
    "Viditelný podpis na stránce i ten v souboru kreslí stejný kód. Text v arabštině, perštině, urdštině, hindštině a bengálštině se vkládá jako obrázek, takže ho nelze označit. Uložené vzhledy jsou v souboru <code>signature-looks.json</code> vedle uložených podpisů. Podepisování z příkazového řádku nemá vlastnoruční podpis ani uložené vzhledy.",
    "Nový komentář má autora jen tehdy, když je jaké jméno zapsat. Pokud zvolíte žádného autora, anotace tuto položku nemá. Příkazový řádek ji zapíše jen s <code>--author</code>."
  ],
  "sl": [
    "Označite <b>Prikaži viden podpis</b> in stran pokaže podpis tak, kot bo videti. Povlecite ga na mesto ali povlecite vogal, da spremenite velikost. Smerne tipke ga premikajo, <code>Shift</code> s smerno tipko pa spremeni velikost. <b>Položaj</b> ga postavi v vogal strani. Kriptografski podpis je z njim ali brez njega enak.",
    "<b>Besedilo podpisa</b> vpiše ime podpisnika, datum, razlog in kraj. <b>Lastnoročni podpis</b> vanj vstavi podpis, ki ste ga shranili v programu. <b>Shrani videz</b> ohrani besedilo, velikost in lastnoročni podpis za naslednjič.",
    "<b>Vrsta podpisa</b> lahko PDF tudi certificira in določi, kaj se še sme spremeniti: nič, izpolnjevanje obrazcev in podpisovanje ali tudi komentarji. Certificiranje mora biti prvi podpis, potem pa lahko drugi podpišejo samo v praznem polju za podpis, ki ga PDF že ima. Pri navadnem podpisu <b>Po podpisu zakleni dokument</b> ne dovoli nobene spremembe in nobenega podpisa za vašim.",
    "<b>Ime pri novih komentarjih</b> v oknu <b>Nastavitve aplikacije</b> spremeni avtorja novih komentarjev in odgovorov v drugo ime ali avtorja izpusti. Obstoječi komentarji ohranijo svojega. V Androidu komentarji nimajo avtorja, dokler ne nastavite imena.",
    "<b>Nedotaknjen, potrdilo ni zaupanja vredno</b> pomeni, da se PDF še vedno ujema s podpisom, vendar za potrdilo podpisnika nihče ne jamči. <b>Zaklep je kršen, spremenjeno po podpisovanju</b> pomeni, da je bil PDF spremenjen, čeprav ga je podpis zaklenil.",
    "Certificirajte ali zaklenite PDF in povlecite viden podpis na mesto na strani.",
    "Podpisovanje, certificiranje in zaklepanje",
    "Podpis, ki certificira, zapiše dovoljenje DocMDP, navaden podpis, ki dokument zaklene, pa zaklep vseh polj. KillerPDF pred podpisovanjem prebere oboje in pove, zakaj PDF ne more sprejeti podpisa. V ukazni vrstici <code>--certify</code> sprejme <code>none</code>, <code>forms</code> ali <code>comments</code>, <code>--lock</code> pa zaklene dokument.",
    "Viden podpis na strani in tisti v datoteki nariše ista koda. Besedilo v arabščini, perzijščini, urdujščini, hindijščini in bengalščini se vstavi kot slika, zato ga ni mogoče izbrati. Shranjeni videzi so v datoteki <code>signature-looks.json</code> poleg shranjenih podpisov. Podpisovanje iz ukazne vrstice nima lastnoročnega podpisa in shranjenih videzov.",
    "Nov komentar ima avtorja samo, kadar obstaja ime za vpis. Če izberete možnost brez avtorja, pripis tega vnosa nima. Ukazna vrstica ga zapiše samo z <code>--author</code>."
  ],
  "hu": [
    "Jelölje be a <b>Látható aláírás megjelenítése</b> beállítást, és az oldal úgy mutatja az aláírást, ahogyan kinézni fog. Húzza a helyére, vagy húzza az egyik sarkát az átméretezéshez. A nyílbillentyűk mozgatják, a <code>Shift</code> és egy nyílbillentyű átméretezi. A <b>Pozíció</b> az oldal egyik sarkába teszi. A kriptográfiai aláírás vele és nélküle is ugyanaz.",
    "Az <b>Aláírás szövege</b> beírja az aláíró nevét, a dátumot, az indokot és a helyet. A <b>Kézzel írt aláírás</b> egy, az alkalmazásban mentett aláírást tesz bele. A <b>Megjelenés mentése</b> megőrzi a szöveget, a méretet és a kézzel írt aláírást a következő alkalomra.",
    "<b>Az aláírás típusa</b> hitelesítheti is a PDF-et, és megadja, mi változhat még: semmi, az űrlapok kitöltése és az aláírás, vagy a megjegyzések is. A hitelesítésnek kell az első aláírásnak lennie, utána mások csak a PDF már meglévő üres aláírásmezőjében írhatnak alá. Normál aláírásnál a <b>Dokumentum zárolása aláírás után</b> semmilyen módosítást és az Öné után újabb aláírást sem enged.",
    "A <b>Név az új megjegyzéseken</b> az <b>Alkalmazásbeállítások</b> ablakban más nevet ad meg az új megjegyzések és válaszok szerzőjeként, vagy elhagyja a szerzőt. A meglévő megjegyzések megtartják a sajátjukat. Androidon a megjegyzéseknek nincs szerzőjük, amíg nem ad meg nevet.",
    "A <b>Sértetlen, a tanúsítvány nem megbízható</b> azt jelenti, hogy a PDF továbbra is egyezik az aláírásával, de semmi sem igazolja az aláíró tanúsítványát. <b>A zárolás sérült, aláírás után módosítva</b> azt jelenti, hogy a PDF-et módosították, pedig egy aláírás zárolta.",
    "Hitelesítsen vagy zároljon egy PDF-et, és húzza a látható aláírást a helyére az oldalon.",
    "Aláírás, hitelesítés és zárolás",
    "A hitelesítő aláírás DocMDP-engedélyt ír, a dokumentumot zároló normál aláírás pedig minden mezőre kiterjedő zárolást. A KillerPDF aláírás előtt mindkettőt beolvassa, és megmondja, miért nem fogadhat egy PDF aláírást. A parancssorban a <code>--certify</code> értéke <code>none</code>, <code>forms</code> vagy <code>comments</code> lehet, a <code>--lock</code> pedig zárolja a dokumentumot.",
    "Az oldalon látható aláírást és a fájlban lévőt ugyanaz a kód rajzolja. Az arab, perzsa, urdu, hindi és bengáli szöveg képként kerül be, ezért nem jelölhető ki. A mentett megjelenések a <code>signature-looks.json</code> fájlban vannak, a mentett aláírások mellett. A parancssori aláírásban nincs kézzel írt aláírás és nincsenek mentett megjelenések.",
    "Egy új megjegyzésnek csak akkor van szerzője, ha van beírható név. Ha a szerző elhagyását választja, a megjegyzésben ez a bejegyzés nem szerepel. A parancssor csak az <code>--author</code> megadásakor írja be."
  ],
  "ru": [
    "Отметьте <b>Показать видимую подпись</b>, и страница покажет подпись такой, какой она будет. Перетащите её на место или потяните за угол, чтобы изменить размер. Клавиши со стрелками перемещают её, а <code>Shift</code> со стрелкой меняет размер. <b>Позиция</b> ставит её в угол страницы. Криптографическая подпись одинакова с ней и без неё.",
    "<b>Текст подписи</b> подставляет имя подписавшего, дату, причину и место. <b>Рукописная подпись</b> помещает внутрь подпись, которую вы сохранили в приложении. <b>Сохранить вид</b> запоминает текст, размер и рукописную подпись на следующий раз.",
    "<b>Тип подписи</b> позволяет также сертифицировать PDF и задать, что ещё можно менять: ничего, заполнение форм и подписание или ещё и комментарии. Сертификация должна быть первой подписью, а после неё другие могут подписать только в пустом поле подписи, которое уже есть в PDF. Для обычной подписи <b>Заблокировать документ после подписания</b> не допускает ни изменений, ни других подписей после вашей.",
    "<b>Имя в новых комментариях</b> в окне <b>Параметры приложения</b> меняет автора новых комментариев и ответов на другое имя или не указывает автора вовсе. Уже имеющиеся комментарии сохраняют своего. На Android у комментариев нет автора, пока вы не зададите имя.",
    "<b>Не нарушена, сертификат недоверенный</b> означает, что PDF по-прежнему соответствует своей подписи, но сертификат подписавшего ничем не подтверждён. <b>Блокировка нарушена, изменён после подписания</b> означает, что PDF изменили, хотя подпись его заблокировала.",
    "Сертифицируйте или заблокируйте PDF и перетащите видимую подпись на место на странице.",
    "Подписание, сертификация и блокировка",
    "Сертифицирующая подпись записывает разрешение DocMDP, а обычная подпись, которая блокирует документ, записывает блокировку всех полей. KillerPDF читает и то и другое перед подписанием и объясняет, почему PDF не может принять подпись. В командной строке <code>--certify</code> принимает <code>none</code>, <code>forms</code> или <code>comments</code>, а <code>--lock</code> блокирует документ.",
    "Видимую подпись на странице и подпись в файле рисует один и тот же код. Текст на арабском, персидском, урду, хинди и бенгальском вставляется как изображение, поэтому его нельзя выделить. Сохранённые виды лежат в <code>signature-looks.json</code> рядом с сохранёнными подписями. При подписании из командной строки нет ни рукописной подписи, ни сохранённых видов.",
    "У нового комментария есть автор, только если есть имя, которое можно записать. Если выбрать вариант без автора, в аннотации не будет этой записи. Командная строка записывает его только с <code>--author</code>."
  ],
  "uk": [
    "Позначте <b>Показувати видимий підпис</b>, і сторінка покаже підпис таким, яким він буде. Перетягніть його на місце або потягніть за кут, щоб змінити розмір. Клавіші зі стрілками пересувають його, а <code>Shift</code> зі стрілкою змінює розмір. <b>Розташування</b> ставить його в кут сторінки. Криптографічний підпис однаковий із ним і без нього.",
    "<b>Текст підпису</b> підставляє ім'я підписувача, дату, причину та місце. <b>Рукописний підпис</b> вставляє всередину підпис, який ви зберегли в застосунку. <b>Зберегти вигляд</b> запам'ятовує текст, розмір і рукописний підпис на наступний раз.",
    "<b>Тип підпису</b> дає змогу також сертифікувати PDF і визначити, що ще можна змінювати: нічого, заповнення форм і підписання або ще й коментарі. Сертифікація має бути першим підписом, а після неї інші можуть підписати лише в порожньому полі підпису, яке вже є в PDF. Для звичайного підпису <b>Заблокувати документ після підписання</b> не дозволяє ні змін, ні інших підписів після вашого.",
    "<b>Ім'я в нових коментарях</b> у вікні <b>Параметри застосунку</b> змінює автора нових коментарів і відповідей на інше ім'я або не вказує автора зовсім. Наявні коментарі зберігають свого. На Android коментарі не мають автора, доки ви не задасте ім'я.",
    "<b>Не порушено, сертифікат недовірений</b> означає, що PDF досі відповідає своєму підпису, але сертифікат підписувача нічим не підтверджено. <b>Блокування порушено, змінено після підписання</b> означає, що PDF змінили, хоча підпис його заблокував.",
    "Сертифікуйте або заблокуйте PDF і перетягніть видимий підпис на місце на сторінці.",
    "Підписання, сертифікація та блокування",
    "Сертифікаційний підпис записує дозвіл DocMDP, а звичайний підпис, який блокує документ, записує блокування всіх полів. KillerPDF читає і те, і те перед підписанням та пояснює, чому PDF не може прийняти підпис. У командному рядку <code>--certify</code> приймає <code>none</code>, <code>forms</code> або <code>comments</code>, а <code>--lock</code> блокує документ.",
    "Видимий підпис на сторінці й підпис у файлі малює той самий код. Текст арабською, перською, урду, гінді та бенгальською вставляється як зображення, тому його не можна виділити. Збережені вигляди лежать у <code>signature-looks.json</code> поруч зі збереженими підписами. Під час підписання з командного рядка немає ні рукописного підпису, ні збережених виглядів.",
    "Новий коментар має автора, лише коли є ім'я, яке можна записати. Якщо вибрати варіант без автора, в анотації не буде цього запису. Командний рядок записує його лише з <code>--author</code>."
  ],
  "kk": [
    "<b>Көрінетін қолтаңба көрсету</b> құсбелгісін қойсаңыз, бет қолтаңбаны дайын күйіндегідей көрсетеді. Оны орнына сүйреңіз немесе өлшемін өзгерту үшін бұрышынан сүйреңіз. Көрсеткі пернелер оны жылжытады, ал <code>Shift</code> көрсеткі пернемен бірге өлшемін өзгертеді. <b>Орналасу</b> оны беттің бұрышына қояды. Криптографиялық қолтаңба онымен де, онсыз да бірдей.",
    "<b>Қолтаңба мәтіні</b> қол қоюшының атын, күнді, себепті және орынды қояды. <b>Қолжазба қолтаңба</b> оның ішіне қолданбада сақтаған қолтаңбаңызды салады. <b>Көріністі сақтау</b> мәтінді, өлшемді және қолжазба қолтаңбаны келесі жолға сақтайды.",
    "<b>Қолтаңба түрі</b> PDF файлын куәландырып, әрі қарай нені өзгертуге болатынын да белгілей алады: ештеңені, пішіндерді толтыру мен қол қоюды немесе түсініктемелерді де. Куәландыру бірінші қолтаңба болуы керек, одан кейін басқалар тек PDF файлында бар бос қолтаңба өрісіне қол қоя алады. Кәдімгі қолтаңбада <b>Қол қойғаннан кейін құжатты құлыптау</b> ешқандай өзгеріске де, сіздікінен кейінгі қолтаңбаға да жол бермейді.",
    "<b>Қолданба параметрлері</b> терезесіндегі <b>Жаңа түсініктемелердегі ат</b> жаңа түсініктемелер мен жауаптардың авторын басқа атқа ауыстырады немесе авторды мүлде жазбайды. Бұрыннан бар түсініктемелердің авторы өзгермейді. Android жүйесінде ат бермейінше түсініктемелерде автор болмайды.",
    "<b>Бүтін, сертификатқа сенім білдірілмеген</b> деген PDF әлі де қолтаңбасына сәйкес келеді, бірақ қол қоюшының сертификатын ештеңе растамайды дегенді білдіреді. <b>Құлып бұзылған, қол қойылғаннан кейін өзгертілген</b> деген қолтаңба құлыптағанына қарамастан PDF өзгертілгенін білдіреді.",
    "PDF файлын куәландырыңыз немесе құлыптаңыз және көрінетін қолтаңбаны беттегі орнына сүйреңіз.",
    "Қол қою, куәландыру және құлыптау",
    "Куәландыратын қолтаңба DocMDP рұқсатын жазады, ал құжатты құлыптайтын кәдімгі қолтаңба барлық өріске құлып жазады. KillerPDF қол қоймас бұрын екеуін де оқып, PDF қолтаңбаны неге қабылдай алмайтынын айтады. Пәрмен жолында <code>--certify</code> <code>none</code>, <code>forms</code> немесе <code>comments</code> мәнін қабылдайды, ал <code>--lock</code> құжатты құлыптайды.",
    "Беттегі көрінетін қолтаңбаны да, файлдағысын да бір код салады. Араб, парсы, урду, хинди және бенгал тіліндегі мәтін сурет ретінде қойылады, сондықтан оны белгілеу мүмкін емес. Сақталған көріністер сақталған қолтаңбалардың жанындағы <code>signature-looks.json</code> файлында тұрады. Пәрмен жолынан қол қойғанда қолжазба қолтаңба да, сақталған көріністер де жоқ.",
    "Жаңа түсініктемеде жазатын ат болғанда ғана автор болады. Авторсыз нұсқаны таңдасаңыз, аннотацияда бұл жазба болмайды. Пәрмен жолы оны тек <code>--author</code> берілгенде жазады."
  ],
  "tr": [
    "<b>Görünür imza göster</b> kutusunu işaretleyin, sayfa imzayı son görünümüyle gösterir. İmzayı yerine sürükleyin veya boyutunu değiştirmek için bir köşesinden sürükleyin. Ok tuşları imzayı taşır, <code>Shift</code> ile bir ok tuşu boyutunu değiştirir. <b>Pozisyon</b> onu sayfanın bir köşesine yerleştirir. Kriptografik imza onunla da onsuz da aynıdır.",
    "<b>İmza metni</b> imzalayanın adını, tarihi, nedeni ve konumu yazar. <b>El yazısı imza</b> içine uygulamada kaydettiğiniz bir imzayı koyar. <b>Görünümü kaydet</b> metni, boyutu ve el yazısı imzayı bir dahaki sefere saklar.",
    "<b>İmza türü</b> PDF'yi onaylayabilir ve sonradan neyin değişebileceğini belirleyebilir: hiçbir şey, form doldurma ve imzalama ya da ayrıca yorumlar. Onaylama ilk imza olmalıdır; sonrasında başkaları yalnızca PDF'de zaten bulunan boş bir imza alanında imzalayabilir. Normal bir imzada <b>İmzaladıktan sonra belgeyi kilitle</b> hiçbir değişikliğe ve sizinkinden sonra başka bir imzaya izin vermez.",
    "<b>Uygulama Ayarları</b> içindeki <b>Yeni yorumlardaki ad</b>, yeni yorumların ve yanıtların yazarını başka bir adla değiştirir veya yazarı hiç yazmaz. Var olan yorumlar kendi yazarını korur. Android'de siz bir ad belirleyene kadar yorumların yazarı olmaz.",
    "<b>Bozulmamış, sertifikaya güvenilmiyor</b>, PDF'nin imzasıyla hâlâ eşleştiği ama imzalayanın sertifikasını hiçbir şeyin doğrulamadığı anlamına gelir. <b>Kilit bozuldu, imzadan sonra değiştirildi</b>, bir imza kilitlemiş olmasına rağmen PDF'nin değiştirildiği anlamına gelir.",
    "Bir PDF'yi onaylayın veya kilitleyin ve görünür imzayı sayfadaki yerine sürükleyin.",
    "İmzalama, onaylama ve kilitleme",
    "Onaylayan bir imza DocMDP izni yazar, belgeyi kilitleyen normal bir imza ise tüm alanları kapsayan bir kilit yazar. KillerPDF imzalamadan önce ikisini de okur ve bir PDF'nin neden imza alamadığını söyler. Komut satırında <code>--certify</code> <code>none</code>, <code>forms</code> veya <code>comments</code> değerini alır, <code>--lock</code> ise belgeyi kilitler.",
    "Sayfadaki görünür imzayı ve dosyadakini aynı çizim kodu oluşturur. Arapça, Farsça, Urduca, Hintçe ve Bengalce metin resim olarak eklenir, bu yüzden seçilemez. Kaydedilen görünümler, kayıtlı imzaların yanındaki <code>signature-looks.json</code> dosyasındadır. Komut satırından imzalarken el yazısı imza ve kayıtlı görünümler yoktur.",
    "Yeni bir yorumun yazarı yalnızca yazılacak bir ad varsa olur. Yazarsız seçeneğinde ek açıklamada bu giriş bulunmaz. Komut satırı bunu yalnızca <code>--author</code> ile yazar."
  ],
  "vi": [
    "Đánh dấu <b>Hiển thị chữ ký trực quan</b> và trang sẽ hiện chữ ký đúng như khi hoàn tất. Kéo chữ ký vào vị trí, hoặc kéo một góc để đổi kích thước. Các phím mũi tên di chuyển chữ ký, còn <code>Shift</code> cùng phím mũi tên đổi kích thước. <b>Vị trí</b> đặt chữ ký vào một góc trang. Chữ ký mật mã vẫn như nhau dù có hay không có phần này.",
    "<b>Văn bản chữ ký</b> điền tên người ký, ngày, lý do và địa điểm. <b>Chữ ký viết tay</b> đặt vào trong một chữ ký bạn đã lưu trong ứng dụng. <b>Lưu kiểu</b> giữ lại văn bản, kích thước và chữ ký viết tay cho lần sau.",
    "<b>Loại chữ ký</b> cũng có thể chứng nhận PDF và quy định những gì còn được thay đổi: không gì cả, điền biểu mẫu và ký, hoặc thêm cả nhận xét. Chứng nhận phải là chữ ký đầu tiên, và sau đó người khác chỉ có thể ký vào một trường chữ ký trống đã có sẵn trong PDF. Với chữ ký thông thường, <b>Khóa tài liệu sau khi ký</b> không cho phép thay đổi nào và không cho ký thêm sau chữ ký của bạn.",
    "<b>Tên trên nhận xét mới</b> trong <b>Cài đặt ứng dụng</b> đổi tác giả của nhận xét và trả lời mới thành một tên khác, hoặc bỏ trống tác giả. Những nhận xét đã có giữ nguyên tác giả của chúng. Trên Android, nhận xét không có tác giả cho đến khi bạn đặt tên.",
    "<b>Nguyên vẹn, chứng chỉ không đáng tin cậy</b> nghĩa là PDF vẫn khớp với chữ ký, nhưng không có gì bảo đảm cho chứng chỉ của người ký. <b>Khóa bị phá vỡ, đã thay đổi sau khi ký</b> nghĩa là PDF đã bị thay đổi dù một chữ ký đã khóa nó.",
    "Chứng nhận hoặc khóa một PDF, và kéo chữ ký hiển thị vào vị trí trên trang.",
    "Ký, chứng nhận và khóa",
    "Chữ ký chứng nhận ghi một quyền DocMDP, còn chữ ký thông thường có khóa tài liệu ghi một khóa trên mọi trường. KillerPDF đọc cả hai trước khi ký và cho biết vì sao một PDF không thể nhận chữ ký. Trên dòng lệnh, <code>--certify</code> nhận <code>none</code>, <code>forms</code> hoặc <code>comments</code>, còn <code>--lock</code> khóa tài liệu.",
    "Chữ ký hiển thị trên trang và chữ ký trong tệp do cùng một mã vẽ ra. Văn bản tiếng Ả Rập, Ba Tư, Urdu, Hindi và Bengal được chèn dưới dạng hình ảnh nên không thể chọn được. Các kiểu đã lưu nằm trong <code>signature-looks.json</code>, cạnh các chữ ký đã lưu. Khi ký bằng dòng lệnh thì không có chữ ký viết tay và kiểu đã lưu.",
    "Nhận xét mới chỉ có tác giả khi có tên để ghi. Nếu chọn không có tác giả, chú thích sẽ không có mục này. Dòng lệnh chỉ ghi mục này khi có <code>--author</code>."
  ],
  "id": [
    "Centang <b>Tampilkan tanda tangan yang terlihat</b> dan halaman menampilkan tanda tangan persis seperti hasilnya. Seret ke tempatnya, atau seret salah satu sudut untuk mengubah ukurannya. Tombol panah memindahkannya, dan <code>Shift</code> dengan tombol panah mengubah ukurannya. <b>Posisi</b> menaruhnya di sudut halaman. Tanda tangan kriptografisnya sama, dengan atau tanpa tampilan ini.",
    "<b>Teks tanda tangan</b> mengisi nama penanda tangan, tanggal, alasan, dan lokasi. <b>Tanda tangan tulisan tangan</b> menaruh tanda tangan yang Anda simpan di aplikasi ke dalamnya. <b>Simpan tampilan</b> menyimpan teks, ukuran, dan tanda tangan tulisan tangan untuk lain kali.",
    "<b>Jenis tanda tangan</b> juga dapat menyertifikasi PDF dan menentukan apa yang masih boleh berubah: tidak ada, pengisian formulir dan penandatanganan, atau komentar juga. Sertifikasi harus menjadi tanda tangan pertama, dan setelah itu orang lain hanya dapat menandatangani di kolom tanda tangan kosong yang sudah ada di PDF. Pada tanda tangan biasa, <b>Kunci dokumen setelah ditandatangani</b> tidak mengizinkan perubahan atau tanda tangan lain setelah milik Anda.",
    "<b>Nama pada komentar baru</b> di <b>Pengaturan Aplikasi</b> mengubah penulis komentar dan balasan baru menjadi nama lain, atau tidak mencantumkan penulis. Komentar yang sudah ada tetap memakai penulisnya. Di Android, komentar tidak memiliki penulis sampai Anda menetapkan nama.",
    "<b>Utuh, sertifikat tidak tepercaya</b> berarti PDF masih cocok dengan tanda tangannya, tetapi tidak ada yang menjamin sertifikat penanda tangan. <b>Kunci rusak, diubah setelah ditandatangani</b> berarti PDF diubah meskipun sebuah tanda tangan telah menguncinya.",
    "Sertifikasi atau kunci PDF, dan seret tanda tangan yang terlihat ke tempatnya di halaman.",
    "Menandatangani, menyertifikasi, dan mengunci",
    "Tanda tangan sertifikasi menulis izin DocMDP, dan tanda tangan biasa yang mengunci dokumen menulis kunci atas semua kolom. KillerPDF membaca keduanya sebelum menandatangani dan menjelaskan mengapa sebuah PDF tidak dapat menerima tanda tangan. Di baris perintah, <code>--certify</code> menerima <code>none</code>, <code>forms</code>, atau <code>comments</code>, dan <code>--lock</code> mengunci dokumen.",
    "Tanda tangan yang terlihat di halaman dan yang ada di file berasal dari kode gambar yang sama. Teks Arab, Persia, Urdu, Hindi, dan Bengali dimasukkan sebagai gambar sehingga tidak dapat dipilih. Tampilan tersimpan ada di <code>signature-looks.json</code>, di samping tanda tangan tersimpan. Penandatanganan dari baris perintah tidak memiliki tanda tangan tulisan tangan maupun tampilan tersimpan.",
    "Komentar baru hanya memiliki penulis jika ada nama yang dapat ditulis. Jika Anda memilih tanpa penulis, anotasi tidak memuat entri itu. Baris perintah hanya menulisnya dengan <code>--author</code>."
  ],
  "nb": [
    "Huk av for <b>Vis en synlig signatur</b>, så viser siden signaturen slik den blir. Dra den på plass, eller dra i et hjørne for å endre størrelsen. Piltastene flytter den, og <code>Shift</code> med en piltast endrer størrelsen. <b>Plassering</b> setter den i et hjørne av siden. Den kryptografiske signaturen er den samme med eller uten den.",
    "<b>Signaturtekst</b> fyller inn navnet på den som signerer, datoen, årsaken og stedet. <b>Håndskrevet signatur</b> legger inn en signatur du har lagret i appen. <b>Lagre utseende</b> tar vare på teksten, størrelsen og den håndskrevne signaturen til neste gang.",
    "<b>Signaturtype</b> kan også sertifisere PDF-en og bestemme hva som fortsatt kan endres: ingenting, utfylling av skjemaer og signering, eller kommentarer i tillegg. Sertifiseringen må være den første signaturen, og etterpå kan andre bare signere i et tomt signaturfelt som PDF-en allerede har. For en vanlig signatur tillater <b>Lås dokumentet etter signering</b> ingen endringer og ingen flere signaturer etter din.",
    "<b>Navn på nye kommentarer</b> i <b>Appinnstillinger</b> endrer forfatteren av nye kommentarer og svar til et annet navn, eller utelater forfatteren. Kommentarer som allerede finnes, beholder sin. På Android har kommentarer ingen forfatter før du angir et navn.",
    "<b>Intakt, sertifikatet er ikke klarert</b> betyr at PDF-en fortsatt stemmer med signaturen, men at ingenting går god for sertifikatet til den som signerte. <b>Låsen er brutt, endret etter signering</b> betyr at PDF-en ble endret selv om en signatur hadde låst den.",
    "Sertifiser eller lås en PDF, og dra en synlig signatur på plass på siden.",
    "Signering, sertifisering og låsing",
    "En sertifiserende signatur skriver en DocMDP-tillatelse, og en vanlig signatur som låser dokumentet, skriver en lås over alle felt. KillerPDF leser begge før signering og forklarer hvorfor en PDF ikke kan ta imot en signatur. På kommandolinjen tar <code>--certify</code> verdiene <code>none</code>, <code>forms</code> eller <code>comments</code>, og <code>--lock</code> låser dokumentet.",
    "Den synlige signaturen på siden og den i filen kommer fra den samme tegnekoden. Tekst på arabisk, persisk, urdu, hindi og bengali settes inn som et bilde, så den kan ikke merkes. Lagrede utseender ligger i <code>signature-looks.json</code> ved siden av de lagrede signaturene. Signering fra kommandolinjen har verken håndskrevet signatur eller lagrede utseender.",
    "En ny kommentar får bare en forfatter når det finnes et navn å skrive. Velger du ingen forfatter, har merknaden ikke denne oppføringen. Kommandolinjen skriver den bare med <code>--author</code>."
  ],
  "sv": [
    "Kryssa i <b>Visa en synlig signatur</b> så visar sidan signaturen som den kommer att se ut. Dra den på plats, eller dra i ett hörn för att ändra storleken. Piltangenterna flyttar den, och <code>Shift</code> med en piltangent ändrar storleken. <b>Position</b> placerar den i ett hörn av sidan. Den kryptografiska signaturen är densamma med eller utan den.",
    "<b>Signaturtext</b> fyller i undertecknarens namn, datumet, orsaken och platsen. <b>Handskriven signatur</b> lägger in en signatur som du har sparat i appen. <b>Spara utseende</b> behåller texten, storleken och den handskrivna signaturen till nästa gång.",
    "<b>Signaturtyp</b> kan också certifiera PDF-filen och ange vad som fortfarande får ändras: ingenting, ifyllning av formulär och signering, eller även kommentarer. Certifieringen måste vara den första signaturen, och därefter kan andra bara signera i ett tomt signaturfält som PDF-filen redan har. För en vanlig signatur tillåter <b>Lås dokumentet efter signering</b> inga ändringar och ingen signatur efter din.",
    "<b>Namn på nya kommentarer</b> i <b>Appinställningar</b> ändrar författaren till nya kommentarer och svar till ett annat namn, eller utelämnar författaren. Kommentarer som redan finns behåller sin. På Android har kommentarer ingen författare förrän du anger ett namn.",
    "<b>Intakt, certifikatet är inte betrott</b> betyder att PDF-filen fortfarande stämmer med sin signatur, men att ingenting går i god för undertecknarens certifikat. <b>Låset är brutet, ändrad efter signering</b> betyder att PDF-filen ändrades trots att en signatur hade låst den.",
    "Certifiera eller lås en PDF, och dra en synlig signatur på plats på sidan.",
    "Signering, certifiering och låsning",
    "En certifierande signatur skriver en DocMDP-behörighet, och en vanlig signatur som låser dokumentet skriver ett lås över alla fält. KillerPDF läser båda före signering och förklarar varför en PDF inte kan ta emot en signatur. På kommandoraden tar <code>--certify</code> värdena <code>none</code>, <code>forms</code> eller <code>comments</code>, och <code>--lock</code> låser dokumentet.",
    "Den synliga signaturen på sidan och den i filen kommer från samma ritkod. Text på arabiska, persiska, urdu, hindi och bengali infogas som en bild och går därför inte att markera. Sparade utseenden finns i <code>signature-looks.json</code> bredvid de sparade signaturerna. Signering från kommandoraden har varken handskriven signatur eller sparade utseenden.",
    "En ny kommentar får en författare bara när det finns ett namn att skriva. Väljer du ingen författare saknar anteckningen den posten. Kommandoraden skriver den bara med <code>--author</code>."
  ],
  "ja": [
    "<b>可視署名を表示する</b>にチェックを入れると、仕上がりどおりの署名がページに表示されます。ドラッグして位置を決め、角をドラッグするとサイズが変わります。矢印キーで移動し、<code>Shift</code> と矢印キーでサイズを変更します。<b>位置</b>を選ぶとページの隅に置かれます。暗号署名そのものは、表示の有無にかかわらず同じです。",
    "<b>署名テキスト</b>には署名者の名前、日付、理由、場所が入ります。<b>手書きの署名</b>で、アプリに保存した署名を中に入れられます。<b>外観を保存</b>を使うと、テキスト、サイズ、手書きの署名を次回のために残せます。",
    "<b>署名の種類</b>では PDF を証明し、その後に変更できる内容を決めることもできます。変更なし、フォームの入力と署名、またはコメントも可から選びます。証明は最初の署名でなければならず、その後ほかの人が署名できるのは、PDF にすでにある空の署名フィールドだけです。通常の署名では、<b>署名後に文書をロックする</b>を選ぶと、変更も自分より後の署名もできなくなります。",
    "<b>アプリの設定</b>の<b>新しいコメントに付ける名前</b>で、新しいコメントと返信の作成者を別の名前に変えたり、作成者なしにしたりできます。既存のコメントの作成者は変わりません。Android では、名前を設定するまでコメントに作成者は付きません。",
    "<b>改ざんなし、証明書は信頼されていません</b>は、PDF は署名と一致しているものの、署名者の証明書を裏付けるものがないことを示します。<b>ロックが無効です。署名後に変更されています</b>は、署名でロックされていた PDF が変更されたことを示します。",
    "PDF を証明またはロックし、可視署名をページ上の位置までドラッグできます。",
    "署名、証明、ロック",
    "証明用の署名は DocMDP の権限を書き込み、文書をロックする通常の署名はすべてのフィールドを対象とするロックを書き込みます。KillerPDF は署名の前に両方を読み取り、PDF が署名を受け付けられない理由を表示します。コマンドラインでは、<code>--certify</code> に <code>none</code>、<code>forms</code>、<code>comments</code> を指定し、<code>--lock</code> で文書をロックします。",
    "ページ上の可視署名とファイル内の署名は、同じ描画コードで作られます。アラビア語、ペルシア語、ウルドゥー語、ヒンディー語、ベンガル語のテキストは画像として入るため、選択できません。保存した外観は、保存済みの署名と同じ場所の <code>signature-looks.json</code> にあります。コマンドラインでの署名では、手書きの署名と保存した外観は使えません。",
    "新しいコメントに作成者が付くのは、書き込む名前があるときだけです。作成者なしを選ぶと、注釈にその項目は入りません。コマンドラインでは <code>--author</code> を指定したときだけ書き込まれます。"
  ],
  "ko": [
    "<b>보이는 서명 표시</b>를 선택하면 페이지에 서명이 완성된 모습 그대로 나타납니다. 끌어서 제자리에 놓거나 모서리를 끌어 크기를 바꾸세요. 화살표 키로 옮기고, <code>Shift</code>와 화살표 키로 크기를 바꿉니다. <b>위치</b>는 서명을 페이지 모서리에 놓습니다. 암호화 서명은 이 표시가 있든 없든 같습니다.",
    "<b>서명 텍스트</b>에는 서명자 이름, 날짜, 이유, 위치가 들어갑니다. <b>손글씨 서명</b>은 앱에 저장한 서명을 그 안에 넣습니다. <b>모양 저장</b>은 텍스트, 크기, 손글씨 서명을 다음에 쓸 수 있도록 보관합니다.",
    "<b>서명 유형</b>에서는 PDF를 인증하고 이후에 바꿀 수 있는 범위도 정할 수 있습니다. 변경 불가, 양식 작성과 서명, 또는 댓글까지 허용 중에서 고릅니다. 인증은 첫 번째 서명이어야 하며, 그 뒤에 다른 사람은 PDF에 이미 있는 빈 서명 필드에만 서명할 수 있습니다. 일반 서명에서 <b>서명 후 문서 잠그기</b>를 선택하면 어떤 변경도, 내 서명 뒤의 다른 서명도 허용되지 않습니다.",
    "<b>앱 설정</b>의 <b>새 댓글에 표시할 이름</b>은 새 댓글과 답글의 작성자를 다른 이름으로 바꾸거나 작성자를 넣지 않습니다. 이미 있는 댓글의 작성자는 그대로입니다. Android에서는 이름을 정할 때까지 댓글에 작성자가 없습니다.",
    "<b>손상 없음, 인증서를 신뢰할 수 없음</b>은 PDF가 서명과 여전히 일치하지만 서명자의 인증서를 보증하는 것이 없다는 뜻입니다. <b>잠금 손상됨, 서명 후 변경됨</b>은 서명으로 잠긴 PDF가 변경되었다는 뜻입니다.",
    "PDF를 인증하거나 잠그고, 보이는 서명을 페이지의 원하는 자리로 끌어다 놓으세요.",
    "서명, 인증, 잠금",
    "인증 서명은 DocMDP 권한을 기록하고, 문서를 잠그는 일반 서명은 모든 필드에 대한 잠금을 기록합니다. KillerPDF는 서명하기 전에 둘 다 읽고, PDF가 서명을 받을 수 없으면 그 이유를 알려 줍니다. 명령줄에서 <code>--certify</code>는 <code>none</code>, <code>forms</code>, <code>comments</code>를 받고, <code>--lock</code>은 문서를 잠급니다.",
    "페이지에 보이는 서명과 파일 속 서명은 같은 그리기 코드로 만들어집니다. 아랍어, 페르시아어, 우르두어, 힌디어, 벵골어 텍스트는 그림으로 들어가므로 선택할 수 없습니다. 저장한 모양은 저장된 서명 옆의 <code>signature-looks.json</code>에 있습니다. 명령줄로 서명할 때는 손글씨 서명과 저장한 모양을 쓸 수 없습니다.",
    "새 댓글에는 기록할 이름이 있을 때만 작성자가 들어갑니다. 작성자 없음을 선택하면 주석에 그 항목이 없습니다. 명령줄에서는 <code>--author</code>를 지정할 때만 기록합니다."
  ],
  "zh-cn": [
    "勾选<b>显示可见签名</b>，页面就会按最终效果显示签名。将它拖到合适的位置，或拖动一角调整大小。方向键可移动签名，<code>Shift</code> 加方向键可调整大小。<b>位置</b>会把它放到页面的一角。无论是否显示，加密签名都相同。",
    "<b>签名文本</b>会填入签名者姓名、日期、原因和地点。<b>手写签名</b>可把您在应用中保存的签名放进去。<b>保存外观</b>会保留文本、大小和手写签名，供下次使用。",
    "<b>签名类型</b>还可以认证 PDF，并设定之后允许更改的内容：不允许任何更改、填写表单和签名，或者还可以添加注释。认证必须是第一个签名，之后其他人只能在 PDF 已有的空签名字段中签名。使用普通签名时，<b>签名后锁定文档</b>不允许任何更改，也不允许在您之后再签名。",
    "<b>应用设置</b>中的<b>新注释上的姓名</b>可将新注释和回复的作者改为其他姓名，或不写作者。已有的注释保留原来的作者。在 Android 上，在您设置姓名之前，注释没有作者。",
    "<b>签名完好，证书不受信任</b>表示 PDF 仍与其签名相符，但签名者的证书没有可信来源担保。<b>锁定已失效，签名后已更改</b>表示 PDF 虽已被签名锁定，却仍被更改过。",
    "认证或锁定 PDF，并将可见签名拖到页面上的合适位置。",
    "签名、认证和锁定",
    "认证签名会写入 DocMDP 权限，锁定文档的普通签名会写入涵盖所有字段的锁定。KillerPDF 会在签名前读取这两项，并说明 PDF 为何不能接受签名。在命令行中，<code>--certify</code> 接受 <code>none</code>、<code>forms</code> 或 <code>comments</code>，<code>--lock</code> 则锁定文档。",
    "页面上的可见签名与文件中的签名由同一段绘制代码生成。阿拉伯语、波斯语、乌尔都语、印地语和孟加拉语文本以图片形式插入，因此无法选中。保存的外观位于 <code>signature-looks.json</code>，与已保存的签名放在一起。通过命令行签名时，不能使用手写签名和已保存的外观。",
    "只有存在可写入的姓名时，新注释才会有作者。如果选择不写作者，批注中就没有该条目。命令行仅在使用 <code>--author</code> 时写入作者。"
  ],
  "zh": [
    "勾選<b>顯示可見簽名</b>，頁面就會依最終效果顯示簽名。將它拖曳到合適的位置，或拖曳一角調整大小。方向鍵可移動簽名，<code>Shift</code> 加方向鍵可調整大小。<b>位置</b>會把它放到頁面的一角。無論是否顯示，加密簽章都相同。",
    "<b>簽名文字</b>會填入簽署者姓名、日期、原因和地點。<b>手寫簽名</b>可把您在應用程式中儲存的簽名放進去。<b>儲存外觀</b>會保留文字、大小和手寫簽名，供下次使用。",
    "<b>簽名類型</b>還可以認證 PDF，並設定之後允許變更的內容：不允許任何變更、填寫表單和簽署，或者還可以加入註解。認證必須是第一個簽名，之後其他人只能在 PDF 已有的空白簽名欄位中簽署。使用一般簽名時，<b>簽署後鎖定文件</b>不允許任何變更，也不允許在您之後再簽署。",
    "<b>應用程式設定</b>中的<b>新註解上的名稱</b>可將新註解和回覆的作者改為其他名稱，或不寫作者。既有的註解保留原來的作者。在 Android 上，在您設定名稱之前，註解沒有作者。",
    "<b>簽章完好，憑證不受信任</b>表示 PDF 仍與其簽章相符，但簽署者的憑證沒有可信來源擔保。<b>鎖定已失效，簽署後已變更</b>表示 PDF 雖已被簽名鎖定，卻仍被變更過。",
    "認證或鎖定 PDF，並將可見簽名拖曳到頁面上的合適位置。",
    "簽署、認證和鎖定",
    "認證簽名會寫入 DocMDP 權限，鎖定文件的一般簽名會寫入涵蓋所有欄位的鎖定。KillerPDF 會在簽署前讀取這兩項，並說明 PDF 為何不能接受簽名。在命令列中，<code>--certify</code> 接受 <code>none</code>、<code>forms</code> 或 <code>comments</code>，<code>--lock</code> 則鎖定文件。",
    "頁面上的可見簽名與檔案中的簽名由同一段繪製程式碼產生。阿拉伯文、波斯文、烏爾都文、印地文和孟加拉文的文字以圖片形式插入，因此無法選取。儲存的外觀位於 <code>signature-looks.json</code>，與已儲存的簽名放在一起。透過命令列簽署時，不能使用手寫簽名和已儲存的外觀。",
    "只有存在可寫入的名稱時，新註解才會有作者。如果選擇不寫作者，註解中就沒有該項目。命令列僅在使用 <code>--author</code> 時寫入作者。"
  ],
  "bn": [
    "<b>দৃশ্যমান স্বাক্ষর দেখান</b> টিক দিলে পৃষ্ঠায় স্বাক্ষরটি যেমন হবে ঠিক তেমন দেখা যায়। এটিকে টেনে জায়গায় বসান, অথবা আকার বদলাতে একটি কোণ ধরে টানুন। তীর কী এটিকে সরায়, আর <code>Shift</code> সহ তীর কী আকার বদলায়। <b>অবস্থান</b> এটিকে পৃষ্ঠার এক কোণে রাখে। এটি থাকুক বা না থাকুক, ক্রিপ্টোগ্রাফিক স্বাক্ষর একই থাকে।",
    "<b>স্বাক্ষরের টেক্সট</b> স্বাক্ষরকারীর নাম, তারিখ, কারণ ও স্থান বসায়। <b>হাতে লেখা স্বাক্ষর</b> অ্যাপে আপনার সংরক্ষিত একটি স্বাক্ষর এর ভেতরে রাখে। <b>চেহারা সংরক্ষণ করুন</b> টেক্সট, আকার ও হাতে লেখা স্বাক্ষর পরের বারের জন্য রেখে দেয়।",
    "<b>স্বাক্ষরের ধরন</b> দিয়ে PDF প্রত্যয়নও করা যায় এবং এরপর কী বদলানো যাবে তা ঠিক করা যায়: কিছুই নয়, ফর্ম পূরণ ও স্বাক্ষর, অথবা মন্তব্যও। প্রত্যয়ন অবশ্যই প্রথম স্বাক্ষর হতে হবে, আর তারপর অন্যরা কেবল PDF-এ আগে থেকে থাকা খালি স্বাক্ষর ঘরে স্বাক্ষর করতে পারে। সাধারণ স্বাক্ষরে <b>স্বাক্ষরের পরে নথি লক করুন</b> কোনো পরিবর্তন বা আপনার পরে আর কোনো স্বাক্ষর করতে দেয় না।",
    "<b>অ্যাপ সেটিংস</b>-এর <b>নতুন মন্তব্যে নাম</b> নতুন মন্তব্য ও উত্তরের লেখক হিসেবে অন্য নাম বসায়, অথবা লেখক বাদ দেয়। আগে থেকে থাকা মন্তব্যে নিজের লেখকই থাকে। Android-এ আপনি নাম না দেওয়া পর্যন্ত মন্তব্যে কোনো লেখক থাকে না।",
    "<b>অক্ষত, সার্টিফিকেট বিশ্বস্ত নয়</b> মানে PDF এখনও তার স্বাক্ষরের সঙ্গে মেলে, কিন্তু স্বাক্ষরকারীর সার্টিফিকেটের নিশ্চয়তা কেউ দেয় না। <b>লক ভঙ্গ হয়েছে, স্বাক্ষরের পরে পরিবর্তিত</b> মানে একটি স্বাক্ষর লক করে রাখলেও PDF বদলানো হয়েছে।",
    "একটি PDF প্রত্যয়ন বা লক করুন, আর দৃশ্যমান স্বাক্ষর টেনে পৃষ্ঠায় তার জায়গায় বসান।",
    "স্বাক্ষর, প্রত্যয়ন ও লক",
    "প্রত্যয়নকারী স্বাক্ষর একটি DocMDP অনুমতি লেখে, আর নথি লক করা সাধারণ স্বাক্ষর সব ঘরের ওপর একটি লক লেখে। KillerPDF স্বাক্ষরের আগে দুটোই পড়ে এবং কোনো PDF কেন স্বাক্ষর নিতে পারে না তা জানায়। কমান্ড লাইনে <code>--certify</code> নেয় <code>none</code>, <code>forms</code> বা <code>comments</code>, আর <code>--lock</code> নথি লক করে।",
    "পৃষ্ঠার দৃশ্যমান স্বাক্ষর ও ফাইলের স্বাক্ষর একই আঁকার কোড থেকে আসে। আরবি, ফারসি, উর্দু, হিন্দি ও বাংলা টেক্সট ছবি হিসেবে বসে, তাই তা নির্বাচন করা যায় না। সংরক্ষিত চেহারাগুলো সংরক্ষিত স্বাক্ষরের পাশে <code>signature-looks.json</code> ফাইলে থাকে। কমান্ড লাইন থেকে স্বাক্ষরে হাতে লেখা স্বাক্ষর বা সংরক্ষিত চেহারা নেই।",
    "লেখার মতো নাম থাকলেই কেবল নতুন মন্তব্যে লেখক থাকে। লেখক ছাড়া বেছে নিলে টীকায় ওই তথ্যটি থাকে না। কমান্ড লাইন এটি কেবল <code>--author</code> দিলে লেখে।"
  ],
  "hi": [
    "<b>दिखने वाला हस्ताक्षर दिखाएँ</b> पर सही का निशान लगाएँ और पृष्ठ हस्ताक्षर को वैसा ही दिखाता है जैसा वह बनेगा। उसे खींचकर जगह पर रखें, या आकार बदलने के लिए कोई कोना खींचें। तीर कुंजियाँ उसे खिसकाती हैं, और <code>Shift</code> के साथ तीर कुंजी आकार बदलती है। <b>स्थिति</b> उसे पृष्ठ के एक कोने में रखती है। क्रिप्टोग्राफ़िक हस्ताक्षर इसके साथ या इसके बिना एक जैसा रहता है।",
    "<b>हस्ताक्षर टेक्स्ट</b> में हस्ताक्षरकर्ता का नाम, तारीख, कारण और स्थान भर जाते हैं। <b>हस्तलिखित हस्ताक्षर</b> ऐप में सहेजा हुआ आपका हस्ताक्षर इसके अंदर रखता है। <b>रूप सहेजें</b> टेक्स्ट, आकार और हस्तलिखित हस्ताक्षर को अगली बार के लिए रख लेता है।",
    "<b>हस्ताक्षर का प्रकार</b> PDF को प्रमाणित भी कर सकता है और तय कर सकता है कि आगे क्या बदला जा सकता है: कुछ नहीं, फ़ॉर्म भरना और हस्ताक्षर करना, या टिप्पणियाँ भी। प्रमाणन पहला हस्ताक्षर होना चाहिए, और उसके बाद दूसरे लोग केवल PDF में पहले से मौजूद खाली हस्ताक्षर फ़ील्ड में हस्ताक्षर कर सकते हैं। सामान्य हस्ताक्षर में <b>हस्ताक्षर के बाद दस्तावेज़ लॉक करें</b> कोई बदलाव या आपके बाद कोई और हस्ताक्षर नहीं होने देता।",
    "<b>ऐप सेटिंग</b> में <b>नई टिप्पणियों पर नाम</b> नई टिप्पणियों और जवाबों के लेखक को किसी दूसरे नाम में बदलता है, या लेखक को छोड़ देता है। पहले से मौजूद टिप्पणियाँ अपना लेखक बनाए रखती हैं। Android पर जब तक आप नाम तय नहीं करते, टिप्पणियों में कोई लेखक नहीं होता।",
    "<b>अक्षुण्ण, प्रमाणपत्र विश्वसनीय नहीं</b> का मतलब है कि PDF अब भी अपने हस्ताक्षर से मेल खाता है, लेकिन हस्ताक्षरकर्ता के प्रमाणपत्र की पुष्टि कोई नहीं करता। <b>लॉक टूट गया, हस्ताक्षर के बाद बदला गया</b> का मतलब है कि हस्ताक्षर से लॉक होने के बावजूद PDF बदला गया।",
    "PDF को प्रमाणित या लॉक करें, और दिखने वाले हस्ताक्षर को खींचकर पृष्ठ पर उसकी जगह रखें।",
    "हस्ताक्षर, प्रमाणन और लॉक",
    "प्रमाणित करने वाला हस्ताक्षर DocMDP अनुमति लिखता है, और दस्तावेज़ लॉक करने वाला सामान्य हस्ताक्षर सभी फ़ील्ड पर लॉक लिखता है। KillerPDF हस्ताक्षर से पहले दोनों को पढ़ता है और बताता है कि कोई PDF हस्ताक्षर क्यों नहीं ले सकता। कमांड लाइन पर <code>--certify</code> <code>none</code>, <code>forms</code> या <code>comments</code> लेता है, और <code>--lock</code> दस्तावेज़ को लॉक करता है।",
    "पृष्ठ पर दिखने वाला हस्ताक्षर और फ़ाइल वाला हस्ताक्षर एक ही ड्रॉइंग कोड से बनते हैं। अरबी, फ़ारसी, उर्दू, हिन्दी और बंगाली टेक्स्ट चित्र के रूप में जाता है, इसलिए उसे चुना नहीं जा सकता। सहेजे गए रूप सहेजे गए हस्ताक्षरों के साथ <code>signature-looks.json</code> में रहते हैं। कमांड लाइन से हस्ताक्षर करने पर हस्तलिखित हस्ताक्षर और सहेजे गए रूप नहीं मिलते।",
    "नई टिप्पणी में लेखक तभी होता है जब लिखने के लिए कोई नाम हो। बिना लेखक का विकल्प चुनने पर एनोटेशन में यह प्रविष्टि नहीं होती। कमांड लाइन इसे केवल <code>--author</code> के साथ लिखती है।"
  ],
  "ar": [
    "حدد <b>إظهار توقيع مرئي</b> فتعرض الصفحة التوقيع كما سيبدو. اسحبه إلى مكانه، أو اسحب إحدى زواياه لتغيير حجمه. تحركه مفاتيح الأسهم، ويغيّر <code>Shift</code> مع مفتاح سهم حجمه. يضعه <b>الموضع</b> في إحدى زوايا الصفحة. التوقيع المشفر هو نفسه معه أو بدونه.",
    "يملأ <b>نص التوقيع</b> اسم الموقّع والتاريخ والسبب والمكان. يضع <b>توقيع بخط اليد</b> داخله توقيعًا حفظته في التطبيق. يحتفظ <b>حفظ المظهر</b> بالنص والحجم والتوقيع بخط اليد للمرة القادمة.",
    "يمكن أن يصدّق <b>نوع التوقيع</b> ملف PDF أيضًا ويحدد ما يجوز تغييره بعد ذلك: لا شيء، أو تعبئة النماذج والتوقيع، أو التعليقات أيضًا. يجب أن يكون التصديق أول توقيع، وبعده لا يستطيع الآخرون التوقيع إلا في حقل توقيع فارغ موجود أصلًا في ملف PDF. ومع التوقيع العادي، لا يسمح <b>قفل المستند بعد التوقيع</b> بأي تغيير ولا بأي توقيع بعد توقيعك.",
    "يغيّر <b>الاسم على التعليقات الجديدة</b> في <b>إعدادات التطبيق</b> مؤلف التعليقات والردود الجديدة إلى اسم آخر، أو يتركها بلا مؤلف. تحتفظ التعليقات الموجودة بمؤلفها. على Android لا يكون للتعليقات مؤلف حتى تحدد اسمًا.",
    "تعني عبارة <b>سليم، الشهادة غير موثوقة</b> أن ملف PDF ما زال مطابقًا لتوقيعه، لكن لا شيء يضمن شهادة الموقّع. وتعني عبارة <b>انكسر القفل، تم التغيير بعد التوقيع</b> أن ملف PDF قد غُيّر مع أن توقيعًا كان قد قفله.",
    "صدّق ملف PDF أو اقفله، واسحب توقيعًا مرئيًا إلى مكانه على الصفحة.",
    "التوقيع والتصديق والقفل",
    "يكتب توقيع التصديق إذن DocMDP، ويكتب التوقيع العادي الذي يقفل المستند قفلًا يشمل كل الحقول. يقرأ KillerPDF كليهما قبل التوقيع ويوضح لماذا لا يقبل ملف PDF توقيعًا. في سطر الأوامر يقبل <code>--certify</code> القيم <code>none</code> أو <code>forms</code> أو <code>comments</code>، ويقفل <code>--lock</code> المستند.",
    "يأتي التوقيع المرئي على الصفحة والتوقيع الموجود في الملف من شيفرة الرسم نفسها. يُدرج النص العربي والفارسي والأردي والهندي والبنغالي كصورة، لذلك لا يمكن تحديده. المظاهر المحفوظة موجودة في <code>signature-looks.json</code> بجانب التوقيعات المحفوظة. لا يتوفر التوقيع بخط اليد ولا المظاهر المحفوظة عند التوقيع من سطر الأوامر.",
    "لا يحمل التعليق الجديد مؤلفًا إلا عند وجود اسم لكتابته. وإذا اخترت عدم ذكر مؤلف، فلن يحتوي التعليق التوضيحي على هذا الإدخال. لا يكتبه سطر الأوامر إلا مع <code>--author</code>."
  ],
  "he": [
    "סמן <b>הצגת חתימה גלויה</b> והעמוד יציג את החתימה כפי שתיראה. גרור אותה למקומה, או גרור פינה כדי לשנות את גודלה. מקשי החצים מזיזים אותה, ו-<code>Shift</code> עם מקש חץ משנה את גודלה. <b>מיקום</b> מציב אותה בפינת העמוד. החתימה הקריפטוגרפית זהה איתה ובלעדיה.",
    "<b>טקסט החתימה</b> ממלא את שם החותם, התאריך, הסיבה והמקום. <b>חתימה בכתב יד</b> מכניסה לתוכה חתימה ששמרת ביישום. <b>שמירת המראה</b> שומרת את הטקסט, הגודל והחתימה בכתב יד לפעם הבאה.",
    "<b>סוג החתימה</b> יכול גם לאשר את ה-PDF ולקבוע מה עדיין מותר לשנות: דבר, מילוי טפסים וחתימה, או גם הערות. האישור חייב להיות החתימה הראשונה, ואחריו אחרים יכולים לחתום רק בשדה חתימה ריק שכבר קיים ב-PDF. בחתימה רגילה, <b>נעילת המסמך לאחר החתימה</b> אינה מתירה שום שינוי ושום חתימה אחרי שלך.",
    "<b>השם בהערות חדשות</b> ב<b>הגדרות היישום</b> מחליף את המחבר של הערות ותגובות חדשות בשם אחר, או משאיר אותן ללא מחבר. הערות שכבר קיימות שומרות על המחבר שלהן. ב-Android אין להערות מחבר עד שתגדיר שם.",
    "<b>שלמה, האישור לא מהימן</b> פירושו שה-PDF עדיין תואם לחתימה שלו, אבל שום דבר אינו ערב לאישור של החותם. <b>הנעילה נפגמה, המסמך שונה לאחר החתימה</b> פירושו שה-PDF שונה אף שחתימה נעלה אותו.",
    "אשר או נעל PDF, וגרור חתימה גלויה למקומה בעמוד.",
    "חתימה, אישור ונעילה",
    "חתימה מאשרת כותבת הרשאת DocMDP, וחתימה רגילה שנועלת את המסמך כותבת נעילה על כל השדות. KillerPDF קורא את שתיהן לפני החתימה ומסביר מדוע PDF אינו יכול לקבל חתימה. בשורת הפקודה, <code>--certify</code> מקבל <code>none</code>, <code>forms</code> או <code>comments</code>, ו-<code>--lock</code> נועל את המסמך.",
    "החתימה הגלויה בעמוד והחתימה שבקובץ נוצרות מאותו קוד ציור. טקסט בערבית, פרסית, אורדו, הינדי ובנגלית נכנס כתמונה, ולכן אי אפשר לסמן אותו. מראות שמורים נמצאים ב-<code>signature-looks.json</code>, לצד החתימות השמורות. בחתימה משורת הפקודה אין חתימה בכתב יד ואין מראות שמורים.",
    "להערה חדשה יש מחבר רק כשיש שם לכתוב. אם בוחרים ללא מחבר, הערך הזה אינו מופיע בהערה. שורת הפקודה כותבת אותו רק עם <code>--author</code>."
  ],
  "fa": [
    "<b>نمایش امضای قابل مشاهده</b> را علامت بزنید تا صفحه امضا را همان‌گونه که خواهد شد نشان دهد. آن را به جای خود بکشید، یا برای تغییر اندازه یک گوشه را بکشید. کلیدهای جهت‌دار آن را جابه‌جا می‌کنند و <code>Shift</code> همراه با کلید جهت‌دار اندازه‌اش را تغییر می‌دهد. <b>موقعیت</b> آن را در گوشه‌ای از صفحه می‌گذارد. امضای رمزنگاری‌شده با آن یا بدون آن یکی است.",
    "<b>متن امضا</b> نام امضاکننده، تاریخ، دلیل و مکان را پر می‌کند. <b>امضای دست‌نویس</b> امضایی را که در برنامه ذخیره کرده‌اید درون آن می‌گذارد. <b>ذخیره ظاهر</b> متن، اندازه و امضای دست‌نویس را برای دفعه بعد نگه می‌دارد.",
    "<b>نوع امضا</b> می‌تواند PDF را تأیید هم بکند و تعیین کند پس از آن چه چیزی می‌تواند تغییر کند: هیچ چیز، پر کردن فرم و امضا، یا نظرها نیز. تأیید باید نخستین امضا باشد و پس از آن دیگران فقط می‌توانند در فیلد امضای خالی‌ای که PDF از پیش دارد امضا کنند. در امضای عادی، <b>قفل کردن سند پس از امضا</b> هیچ تغییری و هیچ امضایی را پس از امضای شما اجازه نمی‌دهد.",
    "<b>نام روی نظرهای جدید</b> در <b>تنظیمات برنامه</b> نویسنده نظرها و پاسخ‌های جدید را به نام دیگری تغییر می‌دهد یا نویسنده را حذف می‌کند. نظرهای موجود نویسنده خود را نگه می‌دارند. در Android تا وقتی نامی تعیین نکنید، نظرها نویسنده ندارند.",
    "<b>دست‌نخورده، گواهی مورد اعتماد نیست</b> یعنی PDF هنوز با امضای خود مطابقت دارد، اما چیزی گواهی امضاکننده را تضمین نمی‌کند. <b>قفل نقض شده است، پس از امضا تغییر کرده است</b> یعنی PDF با آنکه امضایی آن را قفل کرده بود تغییر کرده است.",
    "یک PDF را تأیید یا قفل کنید و امضای قابل مشاهده را به جای خود در صفحه بکشید.",
    "امضا، تأیید و قفل کردن",
    "امضای تأییدکننده یک مجوز DocMDP می‌نویسد و امضای عادی‌ای که سند را قفل می‌کند، قفلی روی همه فیلدها می‌نویسد. KillerPDF پیش از امضا هر دو را می‌خواند و می‌گوید چرا یک PDF نمی‌تواند امضا بپذیرد. در خط فرمان، <code>--certify</code> مقدار <code>none</code>، <code>forms</code> یا <code>comments</code> می‌گیرد و <code>--lock</code> سند را قفل می‌کند.",
    "امضای قابل مشاهده در صفحه و امضای درون فایل از یک کد ترسیم می‌آیند. متن عربی، فارسی، اردو، هندی و بنگالی به‌صورت تصویر وارد می‌شود، پس نمی‌توان آن را انتخاب کرد. ظاهرهای ذخیره‌شده در <code>signature-looks.json</code> کنار امضاهای ذخیره‌شده قرار دارند. امضا از خط فرمان، امضای دست‌نویس و ظاهرهای ذخیره‌شده ندارد.",
    "نظر جدید فقط وقتی نویسنده دارد که نامی برای نوشتن باشد. اگر گزینه بدون نویسنده را انتخاب کنید، حاشیه‌نویسی این مورد را ندارد. خط فرمان آن را فقط با <code>--author</code> می‌نویسد."
  ],
  "ur": [
    "<b>نظر آنے والا دستخط دکھائیں</b> پر نشان لگائیں تو صفحہ دستخط کو ویسا ہی دکھاتا ہے جیسا وہ بنے گا۔ اسے گھسیٹ کر جگہ پر رکھیں، یا سائز بدلنے کے لیے کوئی کونا گھسیٹیں۔ تیر والی کلیدیں اسے ہلاتی ہیں، اور <code>Shift</code> کے ساتھ تیر والی کلید سائز بدلتی ہے۔ <b>پوزیشن</b> اسے صفحے کے ایک کونے میں رکھتی ہے۔ کرپٹوگرافک دستخط اس کے ساتھ یا اس کے بغیر ایک ہی رہتا ہے۔",
    "<b>دستخط کا متن</b> دستخط کنندہ کا نام، تاریخ، وجہ اور مقام بھرتا ہے۔ <b>ہاتھ سے لکھا دستخط</b> ایپ میں آپ کا محفوظ کیا ہوا دستخط اس کے اندر رکھتا ہے۔ <b>انداز محفوظ کریں</b> متن، سائز اور ہاتھ سے لکھا دستخط اگلی بار کے لیے رکھ لیتا ہے۔",
    "<b>دستخط کی قسم</b> PDF کی تصدیق بھی کر سکتی ہے اور طے کر سکتی ہے کہ بعد میں کیا بدلا جا سکتا ہے: کچھ نہیں، فارم بھرنا اور دستخط کرنا، یا تبصرے بھی۔ تصدیق پہلا دستخط ہونا ضروری ہے، اور اس کے بعد دوسرے لوگ صرف PDF میں پہلے سے موجود خالی دستخط کے خانے میں دستخط کر سکتے ہیں۔ عام دستخط میں <b>دستخط کے بعد دستاویز مقفل کریں</b> کسی تبدیلی یا آپ کے بعد کسی اور دستخط کی اجازت نہیں دیتا۔",
    "<b>ایپ کی ترتیبات</b> میں <b>نئے تبصروں پر نام</b> نئے تبصروں اور جوابات کے مصنف کو کسی اور نام سے بدلتا ہے، یا مصنف چھوڑ دیتا ہے۔ پہلے سے موجود تبصرے اپنا مصنف برقرار رکھتے ہیں۔ Android پر جب تک آپ نام مقرر نہ کریں، تبصروں کا کوئی مصنف نہیں ہوتا۔",
    "<b>سالم، سرٹیفکیٹ قابلِ اعتماد نہیں</b> کا مطلب ہے کہ PDF اب بھی اپنے دستخط سے میل کھاتی ہے، لیکن دستخط کنندہ کے سرٹیفکیٹ کی کوئی ضمانت نہیں۔ <b>قفل ٹوٹ گیا، دستخط کے بعد تبدیل کیا گیا</b> کا مطلب ہے کہ دستخط سے مقفل ہونے کے باوجود PDF بدلی گئی۔",
    "PDF کی تصدیق کریں یا اسے مقفل کریں، اور نظر آنے والے دستخط کو گھسیٹ کر صفحے پر اس کی جگہ رکھیں۔",
    "دستخط، تصدیق اور قفل",
    "تصدیقی دستخط DocMDP اجازت لکھتا ہے، اور دستاویز مقفل کرنے والا عام دستخط تمام خانوں پر قفل لکھتا ہے۔ KillerPDF دستخط سے پہلے دونوں کو پڑھتا ہے اور بتاتا ہے کہ کوئی PDF دستخط کیوں نہیں لے سکتی۔ کمانڈ لائن پر <code>--certify</code> <code>none</code>، <code>forms</code> یا <code>comments</code> لیتا ہے، اور <code>--lock</code> دستاویز مقفل کرتا ہے۔",
    "صفحے پر نظر آنے والا دستخط اور فائل کا دستخط ایک ہی ڈرائنگ کوڈ سے بنتے ہیں۔ عربی، فارسی، اردو، ہندی اور بنگالی متن تصویر کے طور پر شامل ہوتا ہے، اس لیے اسے منتخب نہیں کیا جا سکتا۔ محفوظ کیے گئے انداز محفوظ دستخطوں کے ساتھ <code>signature-looks.json</code> میں رہتے ہیں۔ کمانڈ لائن سے دستخط کرنے پر ہاتھ سے لکھا دستخط اور محفوظ انداز دستیاب نہیں ہوتے۔",
    "نئے تبصرے کا مصنف صرف تب ہوتا ہے جب لکھنے کے لیے کوئی نام ہو۔ بغیر مصنف کا انتخاب کرنے پر تشریح میں یہ اندراج نہیں ہوتا۔ کمانڈ لائن اسے صرف <code>--author</code> کے ساتھ لکھتی ہے۔"
  ]
  };
  // What the question about replacing a page with an image names, in the guide and on the technical page.
  var redactWhyKeys = ["ph202_redact_why"];
  var redactWhy = {
    "es": ["La pregunta dice qué lo impide: una imagen, un degradado o un dibujo que sobrepasa el área, un efecto de transparencia sobre ella, texto que KillerPDF no puede leer, una copia oculta de algo que está en el área o una página que KillerPDF no puede desmontar. El comando <code>redact</code> dice lo mismo de cada página."],
    "fr": ["La question indique ce qui bloque : une image, un dégradé ou un dessin qui dépasse de la zone, un effet de transparence qui la recouvre, du texte que KillerPDF ne peut pas lire, une copie masquée d'un élément de la zone ou une page que KillerPDF ne peut pas décomposer. La commande <code>redact</code> le dit aussi pour chaque page."],
    "de": ["Die Rückfrage nennt den Grund: ein Bild, ein Verlauf oder eine Zeichnung, die über den Bereich hinausreicht, ein Transparenzeffekt darüber, Text, den KillerPDF nicht lesen kann, eine verborgene Kopie von etwas im Bereich oder eine Seite, die KillerPDF nicht zerlegen kann. Der Befehl <code>redact</code> nennt ihn für jede Seite ebenfalls."],
    "it": ["La domanda dice che cosa lo impedisce: un'immagine, una sfumatura o un disegno che si estende oltre l'area, un effetto di trasparenza che la copre, testo che KillerPDF non riesce a leggere, una copia nascosta di qualcosa che si trova nell'area o una pagina che KillerPDF non può scomporre. Il comando <code>redact</code> lo dice per ogni pagina."],
    "pt": ["A pergunta diz o que está impedindo: uma imagem, um degradê ou um desenho que ultrapassa a área, um efeito de transparência sobre ela, texto que o KillerPDF não consegue ler, uma cópia oculta de algo que está na área ou uma página que o KillerPDF não consegue desmontar. O comando <code>redact</code> diz o mesmo para cada página."],
    "pl": ["Pytanie podaje, co przeszkadza: obraz, gradient lub rysunek wychodzący poza obszar, efekt przezroczystości na nim, tekst, którego KillerPDF nie może odczytać, ukryta kopia czegoś z obszaru albo strona, której KillerPDF nie potrafi rozłożyć na części. Polecenie <code>redact</code> podaje to samo dla każdej strony."],
    "cs": ["Dotaz uvádí, co překáží: obrázek, barevný přechod nebo kresba přesahující oblast, efekt průhlednosti přes ni, text, který KillerPDF nedokáže přečíst, skrytá kopie něčeho z oblasti nebo stránka, kterou KillerPDF nedokáže rozebrat. Příkaz <code>redact</code> uvádí totéž pro každou stránku."],
    "sl": ["Vprašanje pove, kaj je v napoto: slika, preliv ali risba, ki sega čez območje, učinek prosojnosti čezenj, besedilo, ki ga KillerPDF ne more prebrati, skrita kopija nečesa iz območja ali stran, ki je KillerPDF ne more razstaviti. Ukaz <code>redact</code> pove enako za vsako stran."],
    "hu": ["A kérdés megnevezi az akadályt: a területen túlnyúló kép, színátmenet vagy rajz, a területet fedő átlátszósági effektus, a KillerPDF számára olvashatatlan szöveg, a területen lévő elem rejtett másolata, vagy olyan oldal, amelyet a KillerPDF nem tud részekre bontani. A <code>redact</code> parancs minden oldalnál ugyanezt írja ki."],
    "ru": ["В запросе сказано, что мешает: изображение, градиент или рисунок, выходящий за пределы области, эффект прозрачности поверх неё, текст, который KillerPDF не может прочитать, скрытая копия чего-то из области или страница, которую KillerPDF не может разобрать на части. Команда <code>redact</code> сообщает то же для каждой страницы."],
    "uk": ["У запиті сказано, що заважає: зображення, градієнт або малюнок, який виходить за межі області, ефект прозорості поверх неї, текст, який KillerPDF не може прочитати, прихована копія чогось з області або сторінка, яку KillerPDF не може розібрати на частини. Команда <code>redact</code> повідомляє те саме для кожної сторінки."],
    "kk": ["Сұрау не кедергі екенін айтады: аймақтан шығып тұрған сурет, градиент немесе сызба, оның үстіндегі мөлдірлік әсері, KillerPDF оқи алмайтын мәтін, аймақтағы бір нәрсенің жасырын көшірмесі немесе KillerPDF бөлшектей алмайтын бет. <code>redact</code> пәрмені де әр бет үшін соны айтады."],
    "tr": ["Soru, neyin engel olduğunu söyler: alanın dışına taşan bir resim, renk geçişi veya çizim, alanın üzerindeki bir saydamlık efekti, KillerPDF'in okuyamadığı metin, alandaki bir öğenin gizli kopyası ya da KillerPDF'in parçalarına ayıramadığı bir sayfa. <code>redact</code> komutu da her sayfa için aynısını söyler."],
    "vi": ["Lời nhắc cho biết điều gì cản trở: hình ảnh, dải chuyển màu hoặc hình vẽ vượt ra ngoài vùng, hiệu ứng trong suốt nằm trên vùng, văn bản mà KillerPDF không đọc được, bản sao ẩn của nội dung trong vùng, hoặc trang mà KillerPDF không thể tách rời. Lệnh <code>redact</code> cũng cho biết điều đó với từng trang."],
    "id": ["Pertanyaan itu menyebutkan penghalangnya: gambar, gradasi, atau gambar garis yang melewati batas area, efek transparansi di atasnya, teks yang tidak dapat dibaca KillerPDF, salinan tersembunyi dari sesuatu di area, atau halaman yang tidak dapat diurai KillerPDF. Perintah <code>redact</code> menyebutkan hal yang sama untuk setiap halaman."],
    "nb": ["Spørsmålet sier hva som er i veien: et bilde, en fargeovergang eller en tegning som går ut over området, en gjennomsiktighetseffekt over det, tekst KillerPDF ikke kan lese, en skjult kopi av noe i området, eller en side KillerPDF ikke kan ta fra hverandre. Kommandoen <code>redact</code> sier det samme for hver side."],
    "sv": ["Frågan säger vad som är i vägen: en bild, en toning eller en teckning som sträcker sig utanför området, en genomskinlighetseffekt över det, text som KillerPDF inte kan läsa, en dold kopia av något i området eller en sida som KillerPDF inte kan ta isär. Kommandot <code>redact</code> säger samma sak för varje sida."],
    "ja": ["確認では、何が妨げになっているかが示されます。範囲の外まで続く画像、グラデーション、図形、範囲に重なる透明効果、KillerPDF が読み取れないテキスト、範囲内にあるものの隠れたコピー、KillerPDF が分解できないページのいずれかです。<code>redact</code> コマンドもページごとに同じ理由を表示します。"],
    "ko": ["확인 창은 무엇이 문제인지 알려 줍니다. 영역 밖까지 이어진 그림, 그라데이션 또는 도형, 영역 위의 투명 효과, KillerPDF가 읽을 수 없는 텍스트, 영역 안에 있는 항목의 숨겨진 사본, KillerPDF가 분리할 수 없는 페이지 중 하나입니다. <code>redact</code> 명령도 페이지마다 같은 이유를 알려 줍니다."],
    "zh-cn": ["提示会说明是什么造成了阻碍：超出该区域的图片、渐变或图形，区域上方的透明效果，KillerPDF 无法读取的文本，区域内某些内容的隐藏副本，或 KillerPDF 无法拆分的页面。<code>redact</code> 命令也会逐页说明。"],
    "zh": ["提示會說明是什麼造成了阻礙：超出該區域的圖片、漸層或圖形，區域上方的透明效果，KillerPDF 無法讀取的文字，區域內某些內容的隱藏副本，或 KillerPDF 無法拆解的頁面。<code>redact</code> 命令也會逐頁說明。"],
    "bn": ["প্রশ্নটি বলে দেয় কী বাধা দিচ্ছে: এলাকার বাইরে পর্যন্ত যাওয়া একটি ছবি, গ্রেডিয়েন্ট বা অঙ্কন, এলাকার ওপর স্বচ্ছতার প্রভাব, KillerPDF পড়তে পারে না এমন লেখা, এলাকার কোনো কিছুর লুকানো অনুলিপি, অথবা এমন পৃষ্ঠা যা KillerPDF আলাদা অংশে ভাগ করতে পারে না। <code>redact</code> কমান্ডও প্রতিটি পৃষ্ঠার জন্য একই কথা বলে।"],
    "hi": ["प्रश्न बताता है कि रुकावट क्या है: क्षेत्र से बाहर तक जाने वाला चित्र, ग्रेडिएंट या रेखाचित्र, उसके ऊपर पारदर्शिता प्रभाव, ऐसा टेक्स्ट जिसे KillerPDF नहीं पढ़ सकता, क्षेत्र की किसी चीज़ की छिपी हुई प्रति, या ऐसा पृष्ठ जिसे KillerPDF हिस्सों में नहीं बाँट सकता। <code>redact</code> कमांड भी हर पृष्ठ के लिए यही बताता है।"],
    "ar": ["يوضح السؤال ما الذي يمنع ذلك: صورة أو تدرج لوني أو رسم يتجاوز حدود المنطقة، أو تأثير شفافية فوقها، أو نص لا يستطيع KillerPDF قراءته، أو نسخة مخفية من شيء داخل المنطقة، أو صفحة لا يستطيع KillerPDF تفكيكها. ويذكر الأمر <code>redact</code> السبب نفسه لكل صفحة."],
    "he": ["השאלה אומרת מה מפריע: תמונה, מעבר צבעים או ציור שחורגים מהאזור, אפקט שקיפות מעליו, טקסט ש-KillerPDF לא מצליח לקרוא, עותק מוסתר של משהו שנמצא באזור, או עמוד ש-KillerPDF לא יכול לפרק. הפקודה <code>redact</code> אומרת את אותו הדבר לגבי כל עמוד."],
    "fa": ["این پرسش می‌گوید چه چیزی مانع است: تصویر، گرادیان یا طرحی که از ناحیه بیرون زده است، جلوه شفافیت روی آن، متنی که KillerPDF نمی‌تواند بخواند، نسخه‌ای پنهان از چیزی درون ناحیه، یا صفحه‌ای که KillerPDF نمی‌تواند اجزایش را از هم جدا کند. فرمان <code>redact</code> هم همین را برای هر صفحه می‌گوید."],
    "ur": ["سوال بتاتا ہے کہ رکاوٹ کیا ہے: علاقے سے باہر تک جاتی تصویر، گریڈیئنٹ یا ڈرائنگ، اس کے اوپر شفافیت کا اثر، ایسا متن جسے KillerPDF نہیں پڑھ سکتا، علاقے کی کسی چیز کی چھپی ہوئی نقل، یا ایسا صفحہ جسے KillerPDF حصوں میں الگ نہیں کر سکتا۔ <code>redact</code> کمانڈ بھی ہر صفحے کے لیے یہی بتاتی ہے۔"]
  };
  // The same on the command line, on the technical page.
  var redactWhyCommandKeys = ["pt202_redact_why"];
  var redactWhyCommand = {
    "es": ["Cuando una página solo se puede censurar como imagen, <code>--redact</code> y las macros no guardan nada sin <code>--rasterize</code>, e indican el motivo de cada página."],
    "fr": ["Quand une page ne peut être caviardée que sous forme d'image, <code>--redact</code> et les macros n'enregistrent rien sans <code>--rasterize</code> et donnent la raison pour chaque page."],
    "de": ["Lässt sich eine Seite nur als Bild schwärzen, speichern <code>--redact</code> und Makros ohne <code>--rasterize</code> nichts und nennen für jede Seite den Grund."],
    "it": ["Quando una pagina si può oscurare solo come immagine, <code>--redact</code> e le macro non salvano nulla senza <code>--rasterize</code> e indicano il motivo per ogni pagina."],
    "pt": ["Quando uma página só pode ser tarjada como imagem, <code>--redact</code> e as macros não salvam nada sem <code>--rasterize</code> e informam o motivo de cada página."],
    "pl": ["Gdy stronę można zaczernić tylko jako obraz, <code>--redact</code> i makra bez <code>--rasterize</code> niczego nie zapisują i podają powód dla każdej strony."],
    "cs": ["Pokud lze stránku začernit jen jako obrázek, <code>--redact</code> ani makra bez <code>--rasterize</code> nic neuloží a u každé stránky uvedou důvod."],
    "sl": ["Kadar je stran mogoče prekriti samo kot sliko, <code>--redact</code> in makri brez <code>--rasterize</code> ne shranijo ničesar in za vsako stran navedejo razlog."],
    "hu": ["Ha egy oldal csak képként takarható ki, a <code>--redact</code> és a makrók a <code>--rasterize</code> nélkül semmit sem mentenek, és minden oldalnál megadják az okot."],
    "ru": ["Если скрыть содержимое страницы можно только в виде изображения, <code>--redact</code> и макросы без <code>--rasterize</code> ничего не сохраняют и называют причину для каждой страницы."],
    "uk": ["Якщо приховати вміст сторінки можна лише у вигляді зображення, <code>--redact</code> і макроси без <code>--rasterize</code> нічого не зберігають і називають причину для кожної сторінки."],
    "kk": ["Бетті тек сурет түрінде жасыруға болатын кезде <code>--redact</code> мен макростар <code>--rasterize</code> болмаса ештеңе сақтамайды және әр бет үшін себебін айтады."],
    "tr": ["Bir sayfa yalnızca görüntü olarak karartılabiliyorsa, <code>--redact</code> ve makrolar <code>--rasterize</code> olmadan hiçbir şey kaydetmez ve her sayfa için nedenini bildirir."],
    "vi": ["Khi một trang chỉ có thể che dưới dạng hình ảnh, <code>--redact</code> và macro không lưu gì nếu thiếu <code>--rasterize</code>, và nêu lý do cho từng trang."],
    "id": ["Jika sebuah halaman hanya dapat diredaksi sebagai gambar, <code>--redact</code> dan makro tidak menyimpan apa pun tanpa <code>--rasterize</code>, dan menyebutkan alasannya untuk setiap halaman."],
    "nb": ["Når en side bare kan sladdes som bilde, lagrer <code>--redact</code> og makroer ingenting uten <code>--rasterize</code>, og de oppgir grunnen for hver side."],
    "sv": ["När en sida bara kan maskeras som bild sparar <code>--redact</code> och makron ingenting utan <code>--rasterize</code>, och de anger orsaken för varje sida."],
    "ja": ["画像としてしか墨消しできないページがある場合、<code>--redact</code> とマクロは <code>--rasterize</code> がなければ何も保存せず、ページごとに理由を表示します。"],
    "ko": ["이미지로만 교정할 수 있는 페이지가 있으면 <code>--redact</code>와 매크로는 <code>--rasterize</code> 없이는 아무것도 저장하지 않고 페이지마다 이유를 알려 줍니다."],
    "zh-cn": ["如果某页只能以图像形式涂黑，<code>--redact</code> 和宏在没有 <code>--rasterize</code> 时不会保存任何内容，并会逐页说明原因。"],
    "zh": ["如果某頁只能以影像形式塗黑，<code>--redact</code> 和巨集在沒有 <code>--rasterize</code> 時不會儲存任何內容，並會逐頁說明原因。"],
    "bn": ["কোনো পৃষ্ঠা শুধু ছবি হিসেবে রিড্যাক্ট করা গেলে <code>--rasterize</code> ছাড়া <code>--redact</code> ও ম্যাক্রো কিছুই সংরক্ষণ করে না, এবং প্রতিটি পৃষ্ঠার কারণ জানায়।"],
    "hi": ["जब कोई पृष्ठ केवल छवि के रूप में रिडैक्ट हो सकता है, तो <code>--rasterize</code> के बिना <code>--redact</code> और मैक्रो कुछ भी सहेजते नहीं हैं और हर पृष्ठ का कारण बताते हैं।"],
    "ar": ["عندما لا يمكن حجب صفحة إلا كصورة، لا يحفظ <code>--redact</code> ولا وحدات الماكرو أي شيء دون <code>--rasterize</code>، ويُذكر السبب لكل صفحة."],
    "he": ["כשאפשר להשחיר עמוד רק כתמונה, <code>--redact</code> ופקודות המאקרו לא שומרים דבר בלי <code>--rasterize</code>, ומציינים את הסיבה לכל עמוד."],
    "fa": ["وقتی اطلاعات یک صفحه را فقط به صورت تصویر می‌توان پوشاند، <code>--redact</code> و ماکروها بدون <code>--rasterize</code> چیزی ذخیره نمی‌کنند و دلیل را برای هر صفحه می‌گویند."],
    "ur": ["جب کسی صفحے پر سیاہ کاری صرف تصویر کی صورت میں ہو سکتی ہو تو <code>--redact</code> اور میکرو <code>--rasterize</code> کے بغیر کچھ محفوظ نہیں کرتے، اور ہر صفحے کی وجہ بتاتے ہیں۔"]
  };
  var startToolKeys = ["ph202_start_tool"];
  var startTool = {
    "es": ["<b>Herramienta al abrir un PDF</b>, en <b>Configuración de la aplicación</b>, es <b>Seleccionar</b> o <b>Mano</b>. Con <b>Mano</b>, al arrastrar se mueve la página, un clic sigue abriendo enlaces, rellenando formularios y seleccionando marcas, y un doble clic copia la palabra que hay debajo."],
    "fr": ["<b>Outil à l'ouverture d'un PDF</b>, dans <b>Paramètres de l'application</b>, est <b>Sélectionner</b> ou <b>Main</b>. Avec <b>Main</b>, glisser déplace la page, un clic suit toujours les liens, remplit les formulaires et sélectionne les marques, et un double-clic copie le mot sous le pointeur."],
    "de": ["<b>Werkzeug beim Öffnen einer PDF</b> in den <b>App-Einstellungen</b> ist <b>Auswählen</b> oder <b>Hand</b>. Mit <b>Hand</b> verschiebt Ziehen die Seite, ein Klick folgt weiterhin Links, füllt Formulare aus und wählt Markierungen, und ein Doppelklick kopiert das Wort darunter."],
    "it": ["<b>Strumento all'apertura di un PDF</b>, in <b>Impostazioni app</b>, è <b>Seleziona</b> o <b>Mano</b>. Con <b>Mano</b>, il trascinamento sposta la pagina, un clic apre comunque i link, compila i moduli e seleziona i segni, e un doppio clic copia la parola sotto il puntatore."],
    "pt": ["<b>Ferramenta ao abrir um PDF</b>, em <b>Configurações do aplicativo</b>, é <b>Selecionar</b> ou <b>Mão</b>. Com <b>Mão</b>, arrastar move a página, um clique continua seguindo links, preenchendo formulários e selecionando marcas, e um clique duplo copia a palavra sob o ponteiro."],
    "pl": ["<b>Narzędzie po otwarciu pliku PDF</b> w oknie <b>Ustawienia aplikacji</b> to <b>Wybierz</b> lub <b>Rączka</b>. Przy narzędziu <b>Rączka</b> przeciąganie przesuwa stronę, kliknięcie nadal otwiera łącza, wypełnia formularze i zaznacza adnotacje, a dwukrotne kliknięcie kopiuje słowo pod wskaźnikiem."],
    "cs": ["<b>Nástroj při otevření PDF</b> v okně <b>Nastavení aplikace</b> je <b>Výběr</b> nebo <b>Ručička</b>. S nástrojem <b>Ručička</b> tažení posouvá stránku, kliknutí dál otevírá odkazy, vyplňuje formuláře a vybírá značky a dvojité kliknutí zkopíruje slovo pod ukazatelem."],
    "sl": ["<b>Orodje ob odprtju PDF-ja</b> v oknu <b>Nastavitve aplikacije</b> je <b>Izberi</b> ali <b>Roka</b>. Z orodjem <b>Roka</b> vlečenje premakne stran, klik še vedno odpre povezave, izpolnjuje obrazce in izbere oznake, dvojni klik pa kopira besedo pod kazalcem."],
    "hu": ["Az <b>Eszköz PDF megnyitásakor</b> az <b>Alkalmazásbeállítások</b> ablakban <b>Kijelölés</b> vagy <b>Kéz</b>. A <b>Kéz</b> eszközzel a húzás a lapot mozgatja, a kattintás továbbra is követi a hivatkozásokat, kitölti az űrlapokat és kijelöli a jelöléseket, a dupla kattintás pedig másolja a mutató alatti szót."],
    "ru": ["<b>Инструмент при открытии PDF</b> в окне <b>Параметры приложения</b>: <b>Выделить</b> или <b>Рука</b>. С инструментом <b>Рука</b> перетаскивание двигает страницу, щелчок по-прежнему открывает ссылки, заполняет формы и выделяет пометки, а двойной щелчок копирует слово под указателем."],
    "uk": ["<b>Інструмент під час відкриття PDF</b> у вікні <b>Параметри застосунку</b>: <b>Вибір</b> або <b>Рука</b>. З інструментом <b>Рука</b> перетягування рухає сторінку, клацання й далі відкриває посилання, заповнює форми та вибирає позначки, а подвійне клацання копіює слово під вказівником."],
    "kk": ["<b>Қолданба параметрлері</b> терезесіндегі <b>PDF ашылғандағы құрал</b>: <b>Таңдау</b> немесе <b>Қол</b>. <b>Қол</b> құралымен сүйреу бетті жылжытады, шерту бұрынғыдай сілтемелерді ашады, пішіндерді толтырады және белгілерді таңдайды, ал екі рет шерту көрсеткіш астындағы сөзді көшіреді."],
    "tr": ["<b>Uygulama Ayarları</b> içindeki <b>PDF açıldığında seçili araç</b>, <b>Seç</b> ya da <b>El</b> olabilir. <b>El</b> ile sürüklemek sayfayı taşır, tıklamak yine bağlantıları açar, formları doldurur ve işaretleri seçer, çift tıklamak ise altındaki sözcüğü kopyalar."],
    "vi": ["<b>Công cụ khi mở PDF</b> trong <b>Cài đặt ứng dụng</b> là <b>Chọn</b> hoặc <b>Bàn tay</b>. Với <b>Bàn tay</b>, kéo sẽ di chuyển trang, nhấp vẫn mở liên kết, điền biểu mẫu và chọn dấu, còn nhấp đúp sẽ sao chép từ bên dưới con trỏ."],
    "id": ["<b>Alat saat PDF dibuka</b> di <b>Pengaturan Aplikasi</b> adalah <b>Pilih</b> atau <b>Tangan</b>. Dengan <b>Tangan</b>, menyeret akan menggeser halaman, klik tetap membuka tautan, mengisi formulir, dan memilih tanda, dan klik ganda menyalin kata di bawahnya."],
    "nb": ["<b>Verktøy når en PDF åpnes</b> i <b>Appinnstillinger</b> er <b>Marker</b> eller <b>Hånd</b>. Med <b>Hånd</b> flytter du siden ved å dra, et klikk åpner fortsatt lenker, fyller ut skjemaer og velger merker, og et dobbeltklikk kopierer ordet under pekeren."],
    "sv": ["<b>Verktyg när en PDF öppnas</b> i <b>Appinställningar</b> är <b>Markera</b> eller <b>Hand</b>. Med <b>Hand</b> flyttar du sidan genom att dra, ett klick öppnar fortfarande länkar, fyller i formulär och väljer markeringar, och ett dubbelklick kopierar ordet under pekaren."],
    "ja": ["<b>アプリの設定</b>の<b>PDF を開いたときのツール</b>は、<b>選択</b>または<b>手のひら</b>です。<b>手のひら</b>ではドラッグでページが動き、クリックでは今までどおりリンクを開き、フォームに入力し、マークを選択できます。ダブルクリックすると、その場所の単語がコピーされます。"],
    "ko": ["<b>앱 설정</b>의 <b>PDF를 열 때의 도구</b>는 <b>선택</b> 또는 <b>손</b>입니다. <b>손</b>에서는 끌면 페이지가 움직이고, 클릭하면 그대로 링크를 열고 양식을 채우고 표시를 선택하며, 두 번 클릭하면 그 자리의 단어가 복사됩니다."],
    "zh-cn": ["<b>应用设置</b>中的<b>打开 PDF 时的工具</b>可以是<b>选取</b>或<b>抓手</b>。使用<b>抓手</b>时，拖动会移动页面，单击仍可打开链接、填写表单和选中标记，双击会复制指针下的单词。"],
    "zh": ["<b>應用程式設定</b>中的<b>開啟 PDF 時的工具</b>可以是<b>選取</b>或<b>手形</b>。使用<b>手形</b>時，拖曳會移動頁面，按一下仍可開啟連結、填寫表單和選取標記，按兩下會複製指標下的單字。"],
    "bn": ["<b>অ্যাপ সেটিংস</b>-এ <b>PDF খোলার সময়ের টুল</b> হলো <b>নির্বাচন</b> বা <b>হাত</b>। <b>হাত</b> টুলে টানলে পৃষ্ঠা সরে, ক্লিক করলে আগের মতোই লিঙ্ক খোলে, ফর্ম পূরণ হয় ও চিহ্ন নির্বাচিত হয়, আর ডাবল-ক্লিক করলে নিচের শব্দটি কপি হয়।"],
    "hi": ["<b>ऐप सेटिंग</b> में <b>PDF खुलने पर टूल</b> <b>चुनें</b> या <b>हैंड</b> होता है। <b>हैंड</b> में खींचने से पृष्ठ खिसकता है, क्लिक पहले की तरह लिंक खोलता है, फ़ॉर्म भरता है और निशान चुनता है, और डबल-क्लिक नीचे का शब्द कॉपी करता है।"],
    "ar": ["<b>الأداة عند فتح ملف PDF</b> في <b>إعدادات التطبيق</b> هي <b>تحديد</b> أو <b>يد</b>. مع أداة <b>يد</b> يحرّك السحب الصفحة، ويظل النقر يفتح الروابط ويملأ النماذج ويحدد العلامات، وينسخ النقر المزدوج الكلمة الموجودة تحت المؤشر."],
    "he": ["<b>הכלי בעת פתיחת PDF</b> ב<b>הגדרות היישום</b> הוא <b>בחירה</b> או <b>יד</b>. עם <b>יד</b>, גרירה מזיזה את העמוד, לחיצה עדיין פותחת קישורים, ממלאת טפסים ובוחרת סימונים, ולחיצה כפולה מעתיקה את המילה שמתחת לסמן."],
    "fa": ["<b>ابزار هنگام باز شدن PDF</b> در <b>تنظیمات برنامه</b> یکی از <b>انتخاب</b> یا <b>دست</b> است. با <b>دست</b>، کشیدن صفحه را جابه‌جا می‌کند، کلیک همچنان پیوندها را باز می‌کند، فرم‌ها را پر می‌کند و نشانه‌ها را برمی‌گزیند و دوبار کلیک واژه زیر نشانگر را کپی می‌کند."],
    "ur": ["<b>ایپ کی ترتیبات</b> میں <b>PDF کھلنے پر ٹول</b> <b>منتخب کریں</b> یا <b>ہاتھ</b> ہوتا ہے۔ <b>ہاتھ</b> کے ساتھ گھسیٹنے سے صفحہ ہلتا ہے، کلک پہلے کی طرح لنک کھولتا، فارم بھرتا اور نشان منتخب کرتا ہے، اور ڈبل کلک نیچے کا لفظ کاپی کرتا ہے۔"]
  };
  var railHideKeys = ["ph202_rail_hide"];
  var railHide = {
    "es": ["<b>Ocultar iconos automáticamente</b>, en la misma tarjeta, saca de la ventana los iconos de una barra lateral contraída. Deje el puntero en ese borde y vuelven a aparecer sobre la página."],
    "de": ["<b>Symbole automatisch ausblenden</b> auf derselben Karte schiebt die Symbole einer eingeklappten Seitenleiste aus dem Fenster. Lassen Sie die Maus an diesem Rand ruhen, kommen sie über der Seite zurück."],
    "fr": ["<b>Masquer automatiquement les icônes</b>, sur la même carte, fait sortir de la fenêtre les icônes d'un panneau latéral réduit. Laissez la souris sur ce bord et elles reviennent par-dessus la page."],
    "it": ["<b>Nascondi icone automaticamente</b>, nella stessa scheda, fa uscire dalla finestra le icone di una barra laterale compressa. Lascia il mouse su quel bordo e tornano sopra la pagina."],
    "pt": ["<b>Ocultar ícones automaticamente</b>, no mesmo cartão, tira da janela os ícones de uma barra lateral recolhida. Deixe o mouse nessa borda e eles voltam sobre a página."],
    "cs": ["<b>Automaticky skrývat ikony</b> na téže kartě vysune ikony sbaleného postranního panelu z okna. Nechte myš u tohoto okraje a ikony se vrátí nad stránku."],
    "hu": ["Az <b>Ikonok automatikus elrejtése</b> ugyanazon a kártyán kicsúsztatja az ablakból az összecsukott oldalsáv ikonjait. Hagyja az egeret annál a szélnél, és az ikonok visszatérnek az oldal fölé."],
    "pl": ["<b>Automatycznie ukrywaj ikony</b> na tej samej karcie wysuwa z okna ikony zwiniętego panelu bocznego. Zatrzymaj mysz przy tej krawędzi, a wrócą nad stronę."],
    "sl": ["<b>Samodejno skrij ikone</b> na isti kartici potisne ikone strnjene stranske vrstice iz okna. Miško pustite ob tem robu in ikone se vrnejo nad stran."],
    "ru": ["<b>Автоматически скрывать значки</b> на той же карточке убирает значки свёрнутой боковой панели за край окна. Задержите мышь у этого края, и они вернутся поверх страницы."],
    "uk": ["<b>Автоматично ховати піктограми</b> на тій самій картці прибирає піктограми згорнутої бічної панелі за край вікна. Затримайте мишу біля цього краю, і вони повернуться поверх сторінки."],
    "kk": ["Сол карточкадағы <b>Белгішелерді автоматты жасыру</b> жиналған бүйірлік панельдің белгішелерін терезеден шығарады. Тінтуірді сол шетте ұстап тұрсаңыз, олар беттің үстіне қайтады."],
    "tr": ["Aynı karttaki <b>Simgeleri otomatik gizle</b>, daraltılmış kenar çubuğunun simgelerini pencerenin dışına kaydırır. Fareyi o kenarda bekletin, simgeler sayfanın üzerine geri gelir."],
    "vi": ["<b>Tự động ẩn biểu tượng</b> trên cùng thẻ đó trượt các biểu tượng của thanh bên đã thu gọn ra khỏi cửa sổ. Để chuột ở cạnh đó và chúng trở lại phía trên trang."],
    "id": ["<b>Sembunyikan ikon otomatis</b>, di kartu yang sama, menggeser ikon bilah samping yang diciutkan ke luar jendela. Diamkan mouse di tepi itu dan ikon kembali di atas halaman."],
    "nb": ["<b>Skjul ikonene automatisk</b> på samme kort skyver ikonene til et sammenslått sidepanel ut av vinduet. La musen hvile ved den kanten, så kommer de tilbake over siden."],
    "sv": ["<b>Dölj ikonerna automatiskt</b> på samma kort skjuter ut ikonerna från ett hopfällt sidofält ur fönstret. Låt musen vila vid den kanten så kommer de tillbaka över sidan."],
    "ja": ["同じカードの<b>アイコンを自動的に隠す</b>をオンにすると、折りたたんだサイドバーのアイコンがウィンドウの外に隠れます。その端にマウスを置くと、ページの上に戻ってきます。"],
    "ko": ["같은 카드의 <b>아이콘 자동 숨기기</b>를 켜면 접은 사이드바의 아이콘이 창 밖으로 사라집니다. 그 가장자리에 마우스를 잠시 두면 페이지 위로 다시 나타납니다."],
    "zh-cn": ["同一张卡片上的<b>自动隐藏图标</b>会将折叠后侧边栏的图标滑出窗口。将鼠标停在该边缘，图标就会重新显示在页面上方。"],
    "zh": ["同一張卡片上的<b>自動隱藏圖示</b>會將收合後側邊欄的圖示滑出視窗。將滑鼠停在該邊緣，圖示就會重新顯示在頁面上方。"],
    "bn": ["একই কার্ডের <b>আইকন আপনাআপনি লুকান</b> গুটিয়ে রাখা সাইডবারের আইকনগুলো উইন্ডোর বাইরে সরিয়ে দেয়। সেই প্রান্তে মাউস একটু রাখলে সেগুলো পৃষ্ঠার উপরে ফিরে আসে।"],
    "hi": ["उसी कार्ड पर <b>आइकन अपने आप छिपाएँ</b> सिमटे हुए साइडबार के आइकन विंडो से बाहर खिसका देता है। उस किनारे पर माउस थोड़ी देर रखें और वे पृष्ठ के ऊपर लौट आते हैं।"],
    "ar": ["الخيار <b>إخفاء الأيقونات تلقائيًا</b> على البطاقة نفسها يزيح أيقونات الشريط الجانبي المطوي خارج النافذة. أبقِ الماوس عند تلك الحافة فتعود فوق الصفحة."],
    "he": ["<b>הסתרה אוטומטית של הסמלים</b>, באותו כרטיס, מחליקה את הסמלים של סרגל צד מכווץ אל מחוץ לחלון. השאר את העכבר בקצה הזה והם חוזרים מעל העמוד."],
    "fa": ["<b>پنهان کردن خودکار نمادها</b> در همان کارت، نمادهای نوار کناری جمع‌شده را از پنجره بیرون می‌برد. ماوس را در آن لبه نگه دارید تا روی صفحه برگردند."],
    "ur": ["اسی کارڈ پر <b>آئیکنز خودکار طور پر چھپائیں</b> سمٹی ہوئی سائیڈ بار کے آئیکنز کو ونڈو سے باہر سرکا دیتا ہے۔ ماؤس کو اس کنارے پر ذرا روکیں تو وہ صفحے کے اوپر واپس آ جاتے ہیں۔"]
  };
  var animationsKeys = ["ph202_animations"];
  var animations = {
    "es": ["<b>Animaciones</b>, en <b>Configuración de la aplicación</b>, activa o desactiva el movimiento. Al desactivarlo, los menús, la barra lateral y los cuadros de diálogo aparecen de inmediato."],
    "fr": ["<b>Animations</b>, dans <b>Paramètres de l'application</b>, active ou désactive les mouvements. Sans elles, les menus, le panneau latéral et les boîtes de dialogue apparaissent aussitôt."],
    "de": ["<b>Animationen</b> in den <b>App-Einstellungen</b> schaltet die Bewegungen ein oder aus. Ohne sie erscheinen Menüs, Seitenleiste und Dialoge sofort."],
    "it": ["<b>Animazioni</b>, in <b>Impostazioni app</b>, attiva o disattiva i movimenti. Senza animazioni, i menu, la barra laterale e le finestre di dialogo compaiono subito."],
    "pt": ["<b>Animações</b>, em <b>Configurações do aplicativo</b>, liga ou desliga os movimentos. Sem elas, os menus, a barra lateral e as caixas de diálogo aparecem na hora."],
    "pl": ["<b>Animacje</b> w oknie <b>Ustawienia aplikacji</b> włącza lub wyłącza ruch. Bez animacji menu, panel boczny i okna dialogowe pojawiają się od razu."],
    "cs": ["<b>Animace</b> v okně <b>Nastavení aplikace</b> zapíná a vypíná pohyb. Bez animací se nabídky, postranní panel a dialogová okna zobrazí okamžitě."],
    "sl": ["<b>Animacije</b> v oknu <b>Nastavitve aplikacije</b> vklopi ali izklopi gibanje. Brez animacij se meniji, stranska vrstica in pogovorna okna prikažejo takoj."],
    "hu": ["Az <b>Animációk</b> az <b>Alkalmazásbeállítások</b> ablakban be- vagy kikapcsolja a mozgást. Animációk nélkül a menük, az oldalsáv és a párbeszédablakok azonnal megjelennek."],
    "ru": ["<b>Анимация</b> в окне <b>Параметры приложения</b> включает и выключает движение. Без анимации меню, боковая панель и диалоговые окна появляются сразу."],
    "uk": ["<b>Анімація</b> у вікні <b>Параметри застосунку</b> вмикає та вимикає рух. Без анімації меню, бічна панель і діалогові вікна з'являються одразу."],
    "kk": ["<b>Қолданба параметрлері</b> терезесіндегі <b>Анимациялар</b> қозғалысты қосады немесе өшіреді. Анимациясыз мәзірлер, бүйірлік панель және диалогтік терезелер бірден пайда болады."],
    "tr": ["<b>Uygulama Ayarları</b> içindeki <b>Animasyonlar</b> hareketleri açar veya kapatır. Kapalıyken menüler, kenar çubuğu ve iletişim kutuları anında görünür."],
    "vi": ["<b>Hoạt ảnh</b> trong <b>Cài đặt ứng dụng</b> bật hoặc tắt chuyển động. Khi tắt, menu, thanh bên và hộp thoại hiện ra ngay."],
    "id": ["<b>Animasi</b> di <b>Pengaturan Aplikasi</b> mengaktifkan atau menonaktifkan gerakan. Tanpa animasi, menu, bilah samping, dan kotak dialog langsung muncul."],
    "nb": ["<b>Animasjoner</b> i <b>Appinnstillinger</b> slår bevegelse på eller av. Uten animasjoner vises menyer, sidepanelet og dialogbokser med en gang."],
    "sv": ["<b>Animeringar</b> i <b>Appinställningar</b> slår på eller av rörelser. Utan animeringar visas menyer, sidofältet och dialogrutor direkt."],
    "ja": ["<b>アプリの設定</b>の<b>アニメーション</b>で、動きのオンとオフを切り替えます。オフにすると、メニュー、サイドバー、ダイアログがすぐに表示されます。"],
    "ko": ["<b>앱 설정</b>의 <b>애니메이션</b>에서 움직임을 켜거나 끕니다. 끄면 메뉴, 사이드바, 대화 상자가 바로 나타납니다."],
    "zh-cn": ["<b>应用设置</b>中的<b>动画</b>可打开或关闭动态效果。关闭后，菜单、侧边栏和对话框会立即显示。"],
    "zh": ["<b>應用程式設定</b>中的<b>動畫</b>可開啟或關閉動態效果。關閉後，選單、側邊欄和對話方塊會立即顯示。"],
    "bn": ["<b>অ্যাপ সেটিংস</b>-এর <b>অ্যানিমেশন</b> নড়াচড়া চালু বা বন্ধ করে। বন্ধ থাকলে মেনু, সাইডবার ও ডায়ালগ সঙ্গে সঙ্গে দেখা যায়।"],
    "hi": ["<b>ऐप सेटिंग</b> में <b>एनिमेशन</b> हलचल को चालू या बंद करता है। बंद होने पर मेनू, साइडबार और डायलॉग तुरंत दिखते हैं।"],
    "ar": ["يشغّل خيار <b>الحركات</b> في <b>إعدادات التطبيق</b> الحركة أو يوقفها. عند إيقافه تظهر القوائم والشريط الجانبي ومربعات الحوار فورًا."],
    "he": ["<b>הנפשות</b> ב<b>הגדרות היישום</b> מפעיל או מכבה את התנועה. בלי הנפשות, התפריטים, סרגל הצד ותיבות הדו-שיח מופיעים מיד."],
    "fa": ["<b>پویانمایی‌ها</b> در <b>تنظیمات برنامه</b> حرکت را روشن یا خاموش می‌کند. وقتی خاموش باشد، منوها، نوار کناری و پنجره‌های گفتگو بی‌درنگ ظاهر می‌شوند."],
    "ur": ["<b>ایپ کی ترتیبات</b> میں <b>اینیمیشنز</b> حرکت کو آن یا آف کرتا ہے۔ آف ہونے پر مینو، سائیڈ بار اور ڈائیلاگ فوراً ظاہر ہوتے ہیں۔"]
  };
  function merge(locale) {
    if (!window.I18N || !I18N[locale] || !texts[locale]) return;
    // Each list of keys stands right above its texts, because release.ps1 reads them as pairs.
    [[keys, texts], [animationsKeys, animations], [railHideKeys, railHide], [startToolKeys, startTool],
      [redactWhyKeys, redactWhy], [redactWhyCommandKeys, redactWhyCommand]].forEach(function (table) {
      table[0].forEach(function (key, i) { I18N[locale][key] = table[1][locale][i]; });
    });
  }
  Object.keys(texts).forEach(merge);
  // A language that loads later gets its strings once its own file is in, before the page is translated.
  var files = window.KPDF_LANG_FILES;
  if (files && files.load) {
    var load = files.load;
    files.load = function (lang, done) {
      load.call(files, lang, function () { merge(lang); done(); });
    };
  }
}());
