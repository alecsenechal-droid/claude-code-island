# Claude Code Island

[![CI](https://github.com/alecsenechal-droid/claude-code-island/actions/workflows/ci.yml/badge.svg)](https://github.com/alecsenechal-droid/claude-code-island/actions/workflows/ci.yml)
[![Licence : MIT](https://img.shields.io/badge/licence-MIT-blue.svg)](LICENSE)
![Windows 10/11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4)

**English: [README.md](README.md)**

Des notifications pour [Claude Code](https://code.claude.com) qui disent **quelle session** a besoin de vous et **ce qu'elle demande**, sous forme d'une petite carte au style Windows 11 qui descend du haut de l'écran, au lieu d'une notification générique en bas à droite.

<p align="center">
  <img src="docs/preview-dark-fr.png" alt="Cinq cartes d'exemple en thème sombre : autorisation avec Autoriser/Refuser, question, plan, tâche terminée et erreur" width="49%">
  <img src="docs/preview-light-fr.png" alt="Les mêmes cartes en thème clair" width="49%">
</p>

> Projet communautaire non officiel. Non affilié à Anthropic ni à Microsoft.
>
> **Le logo Claude :** sur votre machine, chaque carte affiche l'icône de Claude pour reconnaître tout de suite qui parle. L'icône est lue au démarrage depuis votre application Claude installée et n'est jamais stockée dans ce dépôt, d'où les captures ci-dessus qui montrent le repli (l'initiale colorée du projet). Sans l'app Claude, ou avec `"logo": false`, c'est ce repli qui s'affiche. L'icône est cerclée d'une couleur propre à chaque session pour les distinguer.

## Pourquoi

Quand Claude Code travaille en arrière-plan, la notification intégrée dit peu : *« Claude needs your permission »*. Avec trois sessions ouvertes, impossible de savoir laquelle ni pourquoi. Cet outil affiche :

| Ce que vous voyez | Source |
|---|---|
| **Dossier du projet + branche git** et une initiale colorée, pour reconnaître chaque session d'un coup d'œil | `cwd` de l'événement |
| **Ce que Claude veut exécuter** (`Bash` : `npm test`, `Edit` : `src/app.ts`…) | `PermissionRequest` |
| **La question et ses choix** | `PermissionRequest` pour `AskUserQuestion` |
| **Le plan** à approuver | `PermissionRequest` pour `ExitPlanMode` |
| **Terminé**, avec les premières lignes du dernier message | `Stop` |
| **Arrêté sur une erreur** | `StopFailure` |
| **En attente de votre réponse**, questions de serveurs MCP, connexion | `Notification`, `Elicitation` |
| Le **titre** de la session ou son premier prompt, pour distinguer deux sessions dans le même dossier | `SessionStart`, `UserPromptSubmit` |

Les cartes qui demandent une action restent affichées jusqu'à ce que vous répondiez ; les autres s'effacent seules. Une carte disparaît dès que vous répondez dans le terminal.

### Design

Construit à partir des lignes directrices Windows 11 / Fluent de Microsoft, pas d'un clone de macOS : coins de 8 px sur la carte et 4 px sur les contrôles, Segoe UI Variable, couleurs d'état de la palette Fluent (information / succès / critique) **avec un pictogramme différent par état**, pour que la couleur ne soit jamais le seul signal, couleur d'accentuation de Windows sur le bouton principal, thème clair/sombre selon Windows, thèmes à contraste élevé respectés, et animations aux courbes Fluent (entrée de 333 ms, sortie de 167 ms avec fondu, 250 ms quand les cartes se réorganisent). Si les effets d'animation sont désactivés dans Windows, les cartes apparaissent sans mouvement. Une carte ne prend jamais le focus clavier et les clics traversent l'ombre transparente.

## Installation

Prérequis : Windows 10 ou 11, Claude Code. Rien d'autre : pas de droits administrateur, pas de SDK. L'outil se compile lui-même avec le compilateur C# fourni avec Windows (environ 3 secondes).

### Avec Claude Code (recommandé)

Collez ceci à Claude :

> Installe claude-code-island depuis https://github.com/alecsenechal-droid/claude-code-island en suivant son CLAUDE.md.

### Ou à la main

```powershell
irm https://raw.githubusercontent.com/alecsenechal-droid/claude-code-island/main/install.ps1 | iex
```

Le script télécharge ce dépôt, le compile dans `~\.claude-code-island`, sauvegarde puis modifie `~\.claude\settings.json` pour ajouter les hooks, et joue une courte démo. Lisez [`install.ps1`](install.ps1) avant si vous voulez : il est court.

**Dernière étape (à faire vous-même) :** Claude et Claude Code ont leurs propres notifications Windows, et les hooks ne peuvent pas les supprimer. Pour ne pas voir chaque alerte en double, désactivez-les dans *Paramètres > Système > Notifications* (`start ms-settings:notifications`).

## Utilisation

Rien à lancer. Claude Code exécute une minuscule commande (`cci.exe hook`, ~60 ms) à chaque événement ; la première démarre un processus en arrière-plan (`cci-island.exe`) qui dessine les cartes. Pour l'essayer :

```powershell
~\.claude-code-island\cci.exe demo
```

| Action | Résultat |
|---|---|
| Cliquer sur une carte | Met au premier plan la fenêtre dont le titre contient le dossier du projet (au mieux) |
| Cliquer sur le **x** | La ferme |
| `Ctrl+Alt+X` | Ferme toutes les cartes |
| Survol | Met en pause le compte à rebours d'effacement |

### La pastille : toutes les sessions d'un coup d'œil

Une fine pastille s'affiche en haut de l'écran dès que Claude Code a signalé une session à l'île. Elle montre un pictogramme et un nom par session, la plus urgente d'abord : un point cerclé **vous attend**, une coche **terminé**, un anneau ouvert **au travail**, une croix **erreur**, deux barres **en attente de votre prochain message**. Survolez-la pour ouvrir la liste complète avec l'état de chaque session et depuis quand ; cliquez une ligne pour aller à la fenêtre de cette session. Les cartes s'empilent juste en dessous. Pour la retirer, ouvrez la liste et cliquez sur **x Masquer** (elle reste masquée), ou lancez `cci.exe pill off` ; `cci.exe pill on` la ramène (équivalent de `"pill": true` dans `config.json`).

<p align="center">
  <img src="docs/preview-pill-dark-fr.png" alt="La pastille fermée puis ouverte, thème sombre" width="49%">
  <img src="docs/preview-pill-light-fr.png" alt="La pastille fermée puis ouverte, thème clair" width="49%">
</p>

### Sur votre téléphone et votre Apple Watch (ntfy)

Loin de votre bureau, envoyez les mêmes alertes à votre iPhone, puis à votre Apple Watch, avec [ntfy](https://ntfy.sh) (gratuit, open source, sans compte).

```powershell
~\.claude-code-island\cci.exe notify-setup     # crée un topic aléatoire privé et affiche les 3 étapes ci-dessous
~\.claude-code-island\cci.exe notify-test      # envoie une alerte de test
```

1. Installez l'app **ntfy** sur l'iPhone et autorisez ses notifications.
2. Dans ntfy, abonnez-vous au topic affiché par `notify-setup` (gardez le serveur `ntfy.sh`).
3. Dans l'app **Watch** de l'iPhone : *Notifications > ntfy > Dupliquer l'iPhone* (réglage par défaut). La montre affiche les alertes quand l'iPhone est verrouillé.

Quand l'envoi a lieu : tout de suite pour chaque carte si vous êtes resté 60 s sans toucher clavier ni souris (`ntfyIdleSec`) ou si `ntfyAlways` est activé ; sinon seulement une carte qui vous attend et reste sans réponse après 10 s (`ntfyDelaySec`). Une carte à laquelle vous répondez à temps n'est jamais envoyée, et les cartes « terminé » ou « erreur » ne le sont pas quand vous travaillez au PC.

**Confidentialité :** le serveur public ntfy n'est pas privé et le nom du topic est le seul secret : `notify-setup` en génère un long et aléatoire, ne le partagez pas. Par défaut seuls le projet, la branche et une phrase simple (« Tâche terminée », « Claude demande la permission ») sont envoyés, jamais les commandes, questions ou messages ; mettez `ntfyContent` à `true` pour les inclure, ou utilisez un [serveur auto-hébergé](https://docs.ntfy.sh/install/) avec `ntfyServer` et `ntfyToken`.

### Autoriser / Refuser depuis la carte (expérimental, désactivé par défaut)

Mettez `"interactive": true` dans la configuration : les cartes d'autorisation reçoivent des boutons **Autoriser** / **Refuser** (`Ctrl+Alt+Y` / `Ctrl+Alt+N`). La réponse repart par le hook `PermissionRequest` de Claude Code. Sans action pendant 20 secondes, ou si vous fermez la carte, Claude Code affiche sa demande habituelle : impossible de rester bloqué. La documentation ne précise pas qu'un hook `PermissionRequest` bloquant peut attendre un clic, d'où le mot *expérimental*. Essai : `cci.exe demo --interactive`.

## Configuration

Fichier facultatif `~\.claude-code-island\config.json` ; toutes les clés sont facultatives. Redémarrez l'île après modification (`cci.exe quit` ; elle repart seule au prochain événement).

| Clé | Défaut | Rôle |
|---|---|---|
| `anchor` | `"top-center"` | `"top-center"` ou `"top-right"` |
| `interactive` | `false` | Boutons Autoriser / Refuser sur les cartes d'autorisation |
| `interactiveTimeoutSec` | `20` | Attente d'un clic, puis retour à la demande de Claude Code (3 à 120) |
| `maxVisible` | `5` | Taille de la pile (1 à 10) ; la plus ancienne carte passive part en premier |
| `ttlDoneSec` / `ttlWaitingSec` / `ttlInfoSec` / `ttlErrorSec` | `8` / `15` / `6` / `20` | Secondes avant l'effacement d'une carte passive |
| `dismissOnProgress` | `true` | Retire une carte d'autorisation quand la transcription montre que la session a avancé |
| `hotkeys` | `true` | `Ctrl+Alt+Y` / `N` / `X` |
| `theme` | `"auto"` | `"auto"`, `"light"` ou `"dark"` |
| `language` | `"auto"` | `"auto"`, `"en"` ou `"fr"` |
| `logo` | `true` | Affiche l'icône Claude de votre app installée (repli : initiale du projet) |
| `pill` | `true` | Pastille permanente listant toutes les sessions |
| `ntfyTopic` | aucun | Active les alertes téléphone / montre (défini par `cci notify-setup`) |
| `ntfyServer` / `ntfyToken` | `"https://ntfy.sh"` / aucun | Serveur à utiliser ; jeton seulement pour un serveur privé |
| `ntfyDelaySec` / `ntfyIdleSec` | `10` / `60` | Délai sans réponse ; seuil « absent » en secondes sans saisie |
| `ntfyAlways` | `false` | Envoie chaque carte tout de suite, même quand vous êtes au PC |
| `ntfyContent` | `false` | Inclut commande / question / résumé dans l'alerte (défaut : titres seulement) |
| `logEvents` | `false` | Journalise aussi le contenu des événements (par défaut : seulement leurs noms) |

## Fonctionnement

```
Claude Code ──hook (JSON sur stdin)──> cci.exe hook ──tube nommé──> cci-island.exe ──> cartes
                                       (~60 ms, async)   (compte courant seulement)   (fenêtres en couches, GDI+)
```

* Un seul code C#, compilé deux fois : `cci.exe` (console : client de hook et CLI) et `cci-island.exe` (même code, sans fenêtre console : l'île en arrière-plan).
* Les hooks sont inscrits dans le fichier de réglages utilisateur en forme exec (`command` + `args`), en `async` sauf `PermissionRequest`.
* Le tube est réservé à votre compte Windows. L'île ne fait aucun appel réseau.

## Confidentialité

Tout reste sur votre machine, sauf si vous activez le canal ntfy (voir plus haut), qui n'envoie que des titres par défaut. L'île ne fait aucun autre appel réseau. Par défaut, `~\.claude-code-island\events.log` ne contient que l'heure, le nom de l'événement, un court identifiant de session et le nom de l'outil (512 Ko maximum). Le texte des commandes n'y figure que si vous activez `logEvents`.

## Dépannage

```powershell
~\.claude-code-island\cci.exe doctor
```

affiche la version, l'état de l'île, le nombre de hooks inscrits et les derniers événements. Joignez ce résultat à vos rapports de bug.

* **Aucune carte :** vérifiez que `doctor` indique `11/11`, puis lancez `cci.exe demo`. Si la démo marche mais pas les événements de Claude Code, tapez `/hooks` dans Claude Code pour voir si les entrées sont chargées.
* **Deux notifications par événement :** désactivez Claude dans *Paramètres > Système > Notifications*.
* **Tout désinstaller :** `~\.claude-code-island\uninstall.ps1` (ou [`uninstall.ps1`](uninstall.ps1) depuis une copie du dépôt). Seules ses propres entrées sont retirées, après sauvegarde.

## Ce qui est vérifié, et ce qui ne l'est pas

L'honnêteté compte plus qu'un README parfait :

* **Vérifié :** les 82 contrôles intégrés (`cci.exe selftest`, exécutés en CI) envoient à la vraie île des événements réalistes construits d'après les schémas documentés de Claude Code : création des cartes, remplacement plutôt que doublons, règles de fermeture, distinction des sessions, limite de pile, aller-retour Autoriser/Refuser, fusion et retrait des réglages sans toucher à vos autres hooks, rendu de 100 à 200 % en thème clair et sombre, états de la pastille. Le canal ntfy est testé contre un faux serveur local : contenu, confidentialité par défaut (titres seulement), « répondu à temps = pas d'envoi » et délai sans réponse.
* **Non vérifié par l'auteur :** le dernier maillon vers le téléphone et la montre (ntfy.sh, puis l'app iPhone, puis l'Apple Watch). Il repose sur l'app iOS de ntfy et sur la duplication des alertes iPhone par la montre ; lancez `cci.exe notify-test` pour le vérifier sur vos appareils.
* **Pas encore vérifié sur de vraies sessions :** que `AskUserQuestion` et `ExitPlanMode` atteignent les hooks `PermissionRequest` dans toutes les versions ; que les hooks se déclenchent pareil dans l'application de bureau Claude que dans la CLI ; qu'un hook `PermissionRequest` bloquant peut attendre un clic (d'où l'option *interactive* à activer soi-même) ; que `session_title` est fourni quand vous renommez une session. Si l'un de ces points ne tient pas, l'île se replie proprement (carte `Notification` simple, premier prompt comme étiquette). Les retours d'usage réel sont les bienvenus.

## Contribuer

Issues et pull requests bienvenues : voir [CONTRIBUTING.md](CONTRIBUTING.md). Assistants IA : voir [CLAUDE.md](CLAUDE.md) / [AGENTS.md](AGENTS.md). Failles de sécurité : [SECURITY.md](SECURITY.md).

## Licence

[MIT](LICENSE)
