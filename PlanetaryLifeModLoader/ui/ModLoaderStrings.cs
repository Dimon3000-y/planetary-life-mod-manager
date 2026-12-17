using Godot;

namespace PlanetaryLife.Modding.Ui;

/// <summary>Mod UI strings in the game's 9 languages. Column order matches lang/translations.csv: en es fr de it zh pt ru ja.</summary>
internal static class ModLoaderStrings
{
	private static readonly string[] Locales = { "en", "es", "fr", "de", "it", "zh", "pt", "ru", "ja" };

	private static readonly string[][] Table =
	{
		new[] { "MODS_BUTTON", "Mods", "Mods", "Mods", "Mods", "Mod", "模组", "Mods", "Моды", "MOD" },
		new[] { "MODS_SUMMARY", "Installed: {0}   Active: {1}   Errors: {2}", "Instalados: {0}   Activos: {1}   Errores: {2}", "Installés : {0}   Actifs : {1}   Erreurs : {2}", "Installiert: {0}   Aktiv: {1}   Fehler: {2}", "Installate: {0}   Attive: {1}   Errori: {2}", "已安装：{0}   已启用：{1}   错误：{2}", "Instalados: {0}   Ativos: {1}   Erros: {2}", "Установлено: {0}   Активно: {1}   Ошибок: {2}", "インストール済み：{0}   有効：{1}   エラー：{2}" },
		new[] { "MODS_LIST", "Installed mods", "Mods instalados", "Mods installés", "Installierte Mods", "Mod installate", "已安装的模组", "Mods instalados", "Установленные моды", "インストール済みMOD" },
		new[] { "MODS_EMPTY", "No mods found.\nPut mod folders into:", "No se encontraron mods.\nColoca las carpetas de mods en:", "Aucun mod trouvé.\nPlacez les dossiers de mods dans :", "Keine Mods gefunden.\nLege Mod-Ordner hier ab:", "Nessuna mod trovata.\nInserisci le cartelle delle mod in:", "未找到模组。\n请将模组文件夹放入：", "Nenhum mod encontrado.\nColoque as pastas dos mods em:", "Моды не найдены.\nПоложите папки модов сюда:", "MODが見つかりません。\nMODフォルダを次の場所に置いてください：" },
		new[] { "MODS_SELECT", "Select a mod to see its details", "Selecciona un mod para ver sus detalles", "Sélectionnez un mod pour voir ses détails", "Wähle einen Mod, um Details zu sehen", "Seleziona una mod per vedere i dettagli", "选择模组以查看详情", "Selecione um mod para ver os detalhes", "Выберите мод, чтобы увидеть подробности", "MODを選択すると詳細が表示されます" },
		new[] { "MODS_STATUS_LOADED", "Loaded", "Cargado", "Chargé", "Geladen", "Caricata", "已加载", "Carregado", "Загружен", "読み込み済み" },
		new[] { "MODS_STATUS_FAILED", "Failed to load", "Error al cargar", "Échec du chargement", "Laden fehlgeschlagen", "Caricamento fallito", "加载失败", "Falha ao carregar", "Ошибка загрузки", "読み込み失敗" },
		new[] { "MODS_STATUS_DISABLED", "Disabled", "Desactivado", "Désactivé", "Deaktiviert", "Disattivata", "已禁用", "Desativado", "Отключён", "無効" },
		new[] { "MODS_STATUS_ENABLE_PENDING", "Will be enabled after restart", "Se activará tras reiniciar", "Sera activé après redémarrage", "Wird nach Neustart aktiviert", "Verrà attivata dopo il riavvio", "重启后启用", "Será ativado após reiniciar", "Будет включён после перезапуска", "再起動後に有効になります" },
		new[] { "MODS_STATUS_DISABLE_PENDING", "Will be disabled after restart", "Se desactivará tras reiniciar", "Sera désactivé après redémarrage", "Wird nach Neustart deaktiviert", "Verrà disattivata dopo il riavvio", "重启后禁用", "Será desativado após reiniciar", "Будет отключён после перезапуска", "再起動後に無効になります" },
		new[] { "MODS_BROKEN", "Invalid mod", "Mod no válido", "Mod invalide", "Ungültiger Mod", "Mod non valida", "无效模组", "Mod inválido", "Повреждённый мод", "無効なMOD" },
		new[] { "MODS_AUTHOR", "Author", "Autor", "Auteur", "Autor", "Autore", "作者", "Autor", "Автор", "作者" },
		new[] { "MODS_VERSION", "Version", "Versión", "Version", "Version", "Versione", "版本", "Versão", "Версия", "バージョン" },
		new[] { "MODS_FOLDER", "Folder", "Carpeta", "Dossier", "Ordner", "Cartella", "文件夹", "Pasta", "Папка", "フォルダ" },
		new[] { "MODS_DESCRIPTION", "Description", "Descripción", "Description", "Beschreibung", "Descrizione", "简介", "Descrição", "Описание", "説明" },
		new[] { "MODS_NO_DESCRIPTION", "No description", "Sin descripción", "Aucune description", "Keine Beschreibung", "Nessuna descrizione", "暂无简介", "Sem descrição", "Описание отсутствует", "説明なし" },
		new[] { "MODS_CONTENTS", "Contents", "Contenido", "Contenu", "Inhalt", "Contenuto", "内容", "Conteúdo", "Содержимое", "内容" },
		new[] { "MODS_CONTENT_CODE", "Code", "Código", "Code", "Code", "Codice", "代码", "Código", "Код", "コード" },
		new[] { "MODS_CONTENT_DATA", "Game data", "Datos del juego", "Données du jeu", "Spieldaten", "Dati di gioco", "游戏数据", "Dados do jogo", "Данные игры", "ゲームデータ" },
		new[] { "MODS_CONTENT_TRANSLATIONS", "Translations", "Traducciones", "Traductions", "Übersetzungen", "Traduzioni", "翻译", "Traduções", "Переводы", "翻訳" },
		new[] { "MODS_CONTENT_PACKS", "Resource packs", "Paquetes de recursos", "Paquets de ressources", "Ressourcenpakete", "Pacchetti di risorse", "资源包", "Pacotes de recursos", "Пакеты ресурсов", "リソースパック" },
		new[] { "MODS_CONTENT_NONE", "Nothing declared", "Nada declarado", "Rien de déclaré", "Nichts deklariert", "Niente dichiarato", "未声明", "Nada declarado", "Не заявлено", "宣言なし" },
		new[] { "MODS_DEPENDENCIES", "Requires", "Requiere", "Nécessite", "Benötigt", "Richiede", "依赖", "Requer", "Требует", "必要" },
		new[] { "MODS_REQUIRED_BY", "Required by", "Requerido por", "Requis par", "Benötigt von", "Richiesto da", "被依赖于", "Necessário para", "Нужен для", "必要とするMOD" },
		new[] { "MODS_DEP_FOUND", "found", "encontrado", "trouvé", "gefunden", "trovato", "已找到", "encontrado", "найден", "検出" },
		new[] { "MODS_DEP_MISSING", "missing", "falta", "introuvable", "fehlt", "mancante", "缺失", "ausente", "не найден", "見つかりません" },
		new[] { "MODS_DEP_OPTIONAL", "optional", "opcional", "optionnel", "optional", "opzionale", "可选", "opcional", "необязательно", "任意" },
		new[] { "MODS_ERROR", "Error", "Error", "Erreur", "Fehler", "Errore", "错误", "Erro", "Ошибка", "エラー" },
		new[] { "MODS_ENABLED", "Enabled", "Activado", "Activé", "Aktiviert", "Attivata", "已启用", "Ativado", "Включён", "有効" },
		new[] { "MODS_OPEN_FOLDER", "Open mods folder", "Abrir carpeta de mods", "Ouvrir le dossier des mods", "Mod-Ordner öffnen", "Apri cartella mod", "打开模组文件夹", "Abrir pasta de mods", "Открыть папку модов", "MODフォルダを開く" },
		new[] { "MODS_SHOW_FOLDER", "Show in folder", "Mostrar en carpeta", "Afficher dans le dossier", "Im Ordner zeigen", "Mostra nella cartella", "在文件夹中显示", "Mostrar na pasta", "Показать в папке", "フォルダで表示" },
		new[] { "MODS_RESTART_NOTICE", "Changes take effect after restarting the game", "Los cambios se aplicarán al reiniciar el juego", "Les changements prendront effet au redémarrage du jeu", "Änderungen werden nach einem Neustart des Spiels wirksam", "Le modifiche avranno effetto dopo il riavvio del gioco", "更改将在重启游戏后生效", "As alterações terão efeito após reiniciar o jogo", "Изменения вступят в силу после перезапуска игры", "変更はゲームの再起動後に反映されます" },
		new[] { "MODS_RESTART", "Restart game", "Reiniciar juego", "Redémarrer le jeu", "Spiel neu starten", "Riavvia gioco", "重启游戏", "Reiniciar jogo", "Перезапустить игру", "ゲームを再起動" },
		new[] { "MODS_WARN_DEPENDENTS", "Other mods depend on this one: {0}. They will not load if it is disabled.", "Otros mods dependen de este: {0}. No se cargarán si lo desactivas.", "D'autres mods dépendent de celui-ci : {0}. Ils ne se chargeront pas s'il est désactivé.", "Andere Mods benötigen diesen: {0}. Sie werden nicht geladen, wenn er deaktiviert ist.", "Altre mod dipendono da questa: {0}. Non verranno caricate se la disattivi.", "其他模组依赖此模组：{0}。禁用后它们将无法加载。", "Outros mods dependem deste: {0}. Eles não serão carregados se ele for desativado.", "От этого мода зависят: {0}. Они не загрузятся, если его отключить.", "他のMODがこのMODに依存しています：{0}。無効にすると読み込まれません。" },
		new[] { "MODS_TRUST", "Mods run code with full access to your computer. Install only mods you trust.", "Los mods ejecutan código con acceso total a tu equipo. Instala solo mods de confianza.", "Les mods exécutent du code avec un accès complet à votre ordinateur. N'installez que des mods de confiance.", "Mods führen Code mit vollem Zugriff auf deinen Computer aus. Installiere nur vertrauenswürdige Mods.", "Le mod eseguono codice con accesso completo al computer. Installa solo mod di cui ti fidi.", "模组会以完整权限在你的电脑上运行代码，请只安装可信的模组。", "Mods executam código com acesso total ao seu computador. Instale apenas mods confiáveis.", "Моды выполняют код с полным доступом к вашему компьютеру. Устанавливайте только те, которым доверяете.", "MODはコンピューターへの完全なアクセス権でコードを実行します。信頼できるMODのみ導入してください。" },
		new[] { "MODS_RESCAN", "Scan folder", "Escanear carpeta", "Analyser le dossier", "Ordner scannen", "Analizza cartella", "扫描文件夹", "Examinar pasta", "Сканировать папку", "フォルダをスキャン" },
		new[] { "MODS_HOTLOADED", "Loaded without restart", "Cargado sin reiniciar", "Chargé sans redémarrage", "Ohne Neustart geladen", "Caricata senza riavvio", "免重启加载", "Carregado sem reiniciar", "Загружен без перезапуска", "再起動なしで読み込み" },
		new[] { "MODS_STORE", "Mod shop", "Tienda de mods", "Boutique de mods", "Mod-Shop", "Negozio mod", "模组商店", "Loja de mods", "Магазин модов", "MODショップ" },
		new[] { "MODS_STORE_REPO", "GitHub repository (owner/name)", "Repositorio de GitHub (usuario/nombre)", "Dépôt GitHub (propriétaire/nom)", "GitHub-Repository (Besitzer/Name)", "Repository GitHub (proprietario/nome)", "GitHub 仓库（作者/名称）", "Repositório do GitHub (usuário/nome)", "Репозиторий GitHub (владелец/имя)", "GitHubリポジトリ（所有者/名前）" },
		new[] { "MODS_STORE_SAVE", "Save", "Guardar", "Enregistrer", "Speichern", "Salva", "保存", "Salvar", "Сохранить", "保存" },
		new[] { "MODS_STORE_REFRESH", "Refresh", "Actualizar", "Actualiser", "Aktualisieren", "Aggiorna", "刷新", "Atualizar", "Обновить", "更新" },
		new[] { "MODS_STORE_EMPTY", "Enter a GitHub repository to browse mod releases", "Introduce un repositorio de GitHub para ver las versiones de mods", "Entrez un dépôt GitHub pour parcourir les versions des mods", "Gib ein GitHub-Repository ein, um Mod-Releases zu durchsuchen", "Inserisci un repository GitHub per sfogliare le release delle mod", "输入 GitHub 仓库以浏览模组版本", "Informe um repositório do GitHub para ver as versões dos mods", "Укажите репозиторий GitHub, чтобы увидеть релизы модов", "GitHubリポジトリを入力してMODのリリースを表示" },
		new[] { "MODS_STORE_LOADING", "Loading releases…", "Cargando versiones…", "Chargement des versions…", "Releases werden geladen…", "Caricamento release…", "正在加载版本…", "Carregando versões…", "Загрузка релизов…", "リリースを読み込み中…" },
		new[] { "MODS_STORE_FOUND", "Releases found: {0}", "Versiones encontradas: {0}", "Versions trouvées : {0}", "Gefundene Releases: {0}", "Release trovate: {0}", "找到版本：{0}", "Versões encontradas: {0}", "Найдено релизов: {0}", "見つかったリリース：{0}" },
		new[] { "MODS_STORE_NO_RELEASES", "No releases with a .zip asset", "No hay versiones con un .zip", "Aucune version avec un .zip", "Keine Releases mit einer .zip-Datei", "Nessuna release con un .zip", "没有带 .zip 的版本", "Nenhuma versão com .zip", "Нет релизов с .zip-архивом", ".zipアセット付きのリリースがありません" },
		new[] { "MODS_STORE_INSTALL", "Install", "Instalar", "Installer", "Installieren", "Installa", "安装", "Instalar", "Установить", "インストール" },
		new[] { "MODS_STORE_DOWNLOADING", "Downloading", "Descargando", "Téléchargement", "Wird heruntergeladen", "Download in corso", "正在下载", "Baixando", "Скачивание", "ダウンロード中" },
		new[] { "MODS_STORE_INSTALLING", "Installing…", "Instalando…", "Installation…", "Wird installiert…", "Installazione…", "正在安装…", "Instalando…", "Установка…", "インストール中…" },
		new[] { "MODS_STORE_DONE", "Installed: {0}", "Instalado: {0}", "Installé : {0}", "Installiert: {0}", "Installata: {0}", "已安装：{0}", "Instalado: {0}", "Установлено: {0}", "インストール済み：{0}" },
		new[] { "MODS_STORE_ERROR", "Store error", "Error de la tienda", "Erreur de la boutique", "Shop-Fehler", "Errore del negozio", "商店错误", "Erro da loja", "Ошибка магазина", "ストアエラー" },
		new[] { "MODS_STORE_RATE_LIMIT", "GitHub rate limit reached, wait a minute", "Límite de GitHub alcanzado, espera un minuto", "Limite GitHub atteinte, attendez une minute", "GitHub-Limit erreicht, warte eine Minute", "Limite GitHub raggiunto, attendi un minuto", "已达到 GitHub 速率限制，请稍候", "Limite do GitHub atingido, aguarde um minuto", "Достигнут лимит GitHub, подождите минуту", "GitHubの制限に達しました。1分ほど待ってください" },
		new[] { "MODS_STORE_NOT_FOUND", "Repository not found", "Repositorio no encontrado", "Dépôt introuvable", "Repository nicht gefunden", "Repository non trovato", "未找到仓库", "Repositório não encontrado", "Репозиторий не найден", "リポジトリが見つかりません" },
		new[] { "MODS_STORE_BAD_REPO", "Repository must look like owner/name", "El repositorio debe ser usuario/nombre", "Le dépôt doit être propriétaire/nom", "Repository muss wie Besitzer/Name aussehen", "Il repository deve essere proprietario/nome", "仓库格式应为 作者/名称", "O repositório deve ser usuário/nome", "Репозиторий должен быть вида владелец/имя", "所有者/名前の形式で入力してください" },
		new[] { "MODS_STORE_BAD_HASH", "SHA256 mismatch, download rejected", "SHA256 no coincide, descarga rechazada", "SHA256 différent, téléchargement refusé", "SHA256 stimmt nicht, Download abgelehnt", "SHA256 non corrispondente, download rifiutato", "SHA256 不匹配，下载已拒绝", "SHA256 não confere, download rejeitado", "SHA256 не совпал, загрузка отклонена", "SHA256が一致しないためダウンロードを拒否しました" },
		new[] { "MODS_STORE_BAD_ZIP", "Archive has no mod.json", "El archivo no tiene mod.json", "L'archive n'a pas de mod.json", "Archiv enthält keine mod.json", "L'archivio non ha mod.json", "压缩包中没有 mod.json", "O arquivo não tem mod.json", "В архиве нет mod.json", "アーカイブにmod.jsonがありません" },
		new[] { "MODS_TUTORIALS", "Modding tutorials", "Tutoriales de modding", "Tutoriels de modding", "Modding-Tutorials", "Tutorial di modding", "模组制作教程", "Tutoriais de modding", "Туториалы по моддингу", "MOD制作チュートリアル" },
		new[] { "MODS_STUDIO", "Modding studio", "Estudio de modding", "Studio de modding", "Modding-Werkstatt", "Studio di modding", "模组制作工坊", "Estúdio de modding", "Мастерская модов", "MOD制作工房" },
		new[] { "MODS_TUTORIALS_COPY", "Copy code", "Copiar código", "Copier le code", "Code kopieren", "Copia codice", "复制代码", "Copiar código", "Скопировать код", "コードをコピー" },
		new[] { "MODS_TUTORIALS_COPIED", "Code copied to clipboard", "Código copiado al portapapeles", "Code copié dans le presse-papiers", "Code in die Zwischenablage kopiert", "Codice copiato negli appunti", "代码已复制到剪贴板", "Código copiado para a área de transferência", "Код скопирован в буфер обмена", "コードをクリップボードにコピーしました" },
		new[] { "MODS_TUTORIALS_CREATE", "Create starter mod", "Crear mod inicial", "Créer un mod de départ", "Starter-Mod erstellen", "Crea mod iniziale", "创建入门模组", "Criar mod inicial", "Создать мод-шаблон", "スターターMODを作成" },
		new[] { "MODS_TUTORIALS_CREATED", "Starter created: {0}. Restart the game to load its content.", "Mod inicial creado: {0}. Reinicia el juego para cargar su contenido.", "Mod de départ créé : {0}. Redémarrez le jeu pour charger son contenu.", "Starter-Mod erstellt: {0}. Starte das Spiel neu, um Inhalte zu laden.", "Mod iniziale creato: {0}. Riavvia il gioco per caricarne il contenuto.", "已创建入门模组：{0}。请重启游戏以加载内容。", "Mod inicial criado: {0}. Reinicie o jogo para carregar o conteúdo.", "Шаблон создан: {0}. Перезапусти игру, чтобы загрузить его содержимое.", "スターターMODを作成しました：{0}。内容を読み込むにはゲームを再起動してください。" },
		new[] { "MODS_TUTORIALS_EXISTS", "This starter already exists: {0}", "Este mod inicial ya existe: {0}", "Ce mod de départ existe déjà : {0}", "Diese Starter-Mod existiert bereits: {0}", "Questo mod iniziale esiste già: {0}", "入门模组已存在：{0}", "Este mod inicial já existe: {0}", "Этот шаблон уже существует: {0}", "このスターターMODは既に存在します：{0}" },
		new[] { "MODS_TUTORIALS_CREATE_ERROR", "Could not create starter mod", "No se pudo crear el mod inicial", "Impossible de créer le mod de départ", "Starter-Mod konnte nicht erstellt werden", "Impossibile creare il mod iniziale", "无法创建入门模组", "Não foi possível criar o mod inicial", "Не удалось создать шаблон мода", "スターターMODを作成できませんでした" },
	};

	internal static void Register()
	{
		for (int column = 0; column < Locales.Length; column++)
		{
			Translation translation = new Translation { Locale = Locales[column] };
			foreach (string[] row in Table)
			{
				translation.AddMessage(row[0], row[column + 1]);
			}
			TranslationServer.AddTranslation(translation);
		}
	}
}
