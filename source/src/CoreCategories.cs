using System;
using System.Collections.Generic;

namespace TimeTracker
{
    /// <summary>
    /// Sorts an app into a category from what is known about it without asking anyone: its program file's name, the
    /// folder it is installed in and the name its publisher gave it. In order, the first that says something wins:
    /// 1. the program file is a known app (<see cref="Known"/>, also without a trailing 64 / 32 / x64);
    /// 2. it sits in a game library (Steam, Epic, GOG, Xbox...);
    /// 3. it sits in the Windows folder: part of Windows;
    /// 4. a word in its name or folders says what it is ("Setup", "Player", "Studio", "JetBrains"...): <see cref="Words"/>,
    ///    asked in the order System, Games, Social, Browsing, Work, Entertainment, so "Visual Studio Installer" is System
    ///    and "Video Editor" is Work;
    /// 5. nothing at all is known: "Other", the last resort.
    /// A category the user picked always wins over this (AppInfo.Category). Answers are remembered, because every
    /// refresh asks for every app.
    /// </summary>
    public static class CategoryGuess
    {
        static readonly Dictionary<string, string> Known = BuildKnown();
        static readonly Dictionary<string, string> Words = BuildWords();
        static readonly Dictionary<string, string> Cache = new Dictionary<string, string>(StringComparer.Ordinal);
        const int CacheMax = 5000;

        /// <summary>How many program files the list knows (for the tests).</summary>
        public static int KnownCount { get { return Known.Count; } }

        static readonly string[] GameFolders =
        {
            "\\steamapps\\common\\", "\\epic games\\", "\\gog galaxy\\games\\", "\\gog games\\", "\\xboxgames\\",
            "\\riot games\\", "\\ea games\\", "\\ubisoft game launcher\\games\\", "\\battle.net\\", "\\games\\",
            "\\origin games\\", "\\rockstar games\\", "\\amazon games\\", "\\itch\\apps\\", "\\modifiablewindowsapps\\"
        };

        // the order the word lists are asked in: an installer or a driver panel of anything is System first
        static readonly string[] WordOrder = { "System", "Games", "Social", "Browsing", "Work", "Entertainment" };

        // word endings that say enough inside a longer word ("gamelauncher", "mediaplayer", "xyzinstaller")
        static readonly string[][] Endings =
        {
            new[] { "installer", "System" }, new[] { "uninstall", "System" }, new[] { "updater", "System" }, new[] { "setup", "System" },
            new[] { "launcher", "Games" }, new[] { "messenger", "Social" }, new[] { "player", "Entertainment" },
            new[] { "browser", "Browsing" }, new[] { "studio", "Work" }, new[] { "editor", "Work" }
        };

        public static string Guess(string exe, string path, string name)
        {
            string key = (exe ?? "") + "\n" + (path ?? "") + "\n" + (name ?? "");
            string c;
            lock (Cache) if (Cache.TryGetValue(key, out c)) return c;
            c = Work(exe, path, name);
            lock (Cache)
            {
                if (Cache.Count >= CacheMax) Cache.Clear();
                Cache[key] = c;
            }
            return c;
        }

        static string Work(string exe, string path, string name)
        {
            string c;
            string stem = Stem(exe);
            if (stem.Length > 0)
            {
                if (Known.TryGetValue(stem, out c)) return c;
                string bare = NoBits(stem);
                if (bare.Length != stem.Length && Known.TryGetValue(bare, out c)) return c;
            }
            string p = string.IsNullOrEmpty(path) ? "" : path.ToLowerInvariant();
            foreach (string f in GameFolders) if (p.Contains(f)) return "Games";
            if (p.Contains(":\\windows\\")) return "System";

            // the words of the publisher's name, the program file and its folders (not the drive, not the file itself twice)
            var words = new List<string>();
            AddWords(words, name);
            AddWords(words, stem);
            int cut = p.LastIndexOf('\\');
            if (cut > 0) AddWords(words, p.Substring(0, cut));
            if (words.Count == 0) return "Other";

            var hit = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (string w in words)
            {
                if (Words.TryGetValue(w, out c)) { hit[c] = true; continue; }
                foreach (string[] e in Endings)
                    if (w.Length > e[0].Length && w.EndsWith(e[0], StringComparison.Ordinal)) { hit[e[1]] = true; break; }
            }
            foreach (string cat in WordOrder) if (hit.ContainsKey(cat)) return cat;
            return "Other";
        }

        /// <summary>"Chrome.EXE" -> "chrome"; a key with a folder in front ("some game\game.exe") -> "game".</summary>
        static string Stem(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return "";
            string s = AppNames.FileOf(exe).Trim().ToLowerInvariant();
            return s.EndsWith(".exe", StringComparison.Ordinal) ? s.Substring(0, s.Length - 4) : s;
        }

        /// <summary>"pycharm64" -> "pycharm", "obs32" -> "obs", "foo_x64" -> "foo".</summary>
        static string NoBits(string stem)
        {
            foreach (string end in new[] { "_x64", "-x64", "x64", "_x86", "-x86", "64", "32" })
                if (stem.Length > end.Length + 1 && stem.EndsWith(end, StringComparison.Ordinal))
                    return stem.Substring(0, stem.Length - end.Length).TrimEnd('-', '_', ' ', '.');
            return stem;
        }

        /// <summary>Lower-case runs of letters and digits.</summary>
        static void AddWords(List<string> into, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            int start = -1;
            for (int i = 0; i <= text.Length; i++)
            {
                bool part = i < text.Length && char.IsLetterOrDigit(text[i]);
                if (part && start < 0) start = i;
                else if (!part && start >= 0)
                {
                    if (i - start >= 2) into.Add(text.Substring(start, i - start).ToLowerInvariant());
                    start = -1;
                }
            }
        }

        static void Put(Dictionary<string, string> d, string cat, string list)
        {
            foreach (string e in list.Split(list.IndexOf('|') >= 0 ? '|' : ' '))
            {
                if (e.Length == 0) continue;
                if (d.ContainsKey(e)) throw new InvalidOperationException("CategoryGuess: \"" + e + "\" is listed twice");
                d[e] = cat;
            }
        }

        /// <summary>Program files by name, without ".exe" (names with a space are in the lists split by |).</summary>
        static Dictionary<string, string> BuildKnown()
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);

            Put(d, "Browsing", "chrome msedge firefox brave opera opera_gx vivaldi iexplore arc zen librewolf waterfox chromium tor " +
                               "thorium floorp palemoon maxthon duckduckgo seamonkey browser yandex whale sidekick");

            Put(d, "Social", "discord discordptb discordcanary slack teams ms-teams msteams telegram whatsapp signal zoom skype " +
                             "messenger element viber line wechat weixin qq guilded teamspeak ts3client_win64 mumble webex webexmta " +
                             "ciscocollabhost lync revolt threema kakaotalk vesktop beeper caprine ferdium franz rambox " +
                             "phoneexperiencehost yourphone");

            Put(d, "Work", "code cursor windsurf vscodium devenv blend idea pycharm webstorm clion goland phpstorm datagrip rubymine " +
                           "rider dataspell rustrover fleet studio eclipse netbeans atom vim gvim nvim nvim-qt neovide emacs runemacs " +
                           "notepad notepad++ notepad3 sublime_text sublime_merge zed textpad ultraedit uedit kate wordpad write " +
                           "winword excel powerpnt outlook olk hxoutlook onenote onenoteim msaccess mspub visio winproj " +
                           "soffice swriter scalc simpress sdraw sbase wps et wpp wpspdf thunderbird mailspring emclient " +
                           "acrobat acrord32 foxitpdfreader foxitreader foxitpdfeditor foxitphantompdf sumatrapdf pdfxedit okular " +
                           "obsidian notion evernote logseq typora joplin zotero anki mendeley scrivener xmind " +
                           "windowsterminal cmd powershell powershell_ise pwsh wt wsl wslhost ubuntu debian putty kitty winscp " +
                           "filezilla mobaxterm alacritty wezterm-gui mintty bash git-bash tabby hyper warp " +
                           "githubdesktop gitkraken sourcetree fork gitextensions smartgit tortoisegitproc " +
                           "docker postman insomnia dbeaver ssms heidisql pgadmin4 mysqlworkbench azuredatastudio " +
                           "tableplus navicat sqldeveloper sqlitestudio wireshark fiddler " +
                           "figma photoshop illustrator afterfx premiere indesign lightroom lightroomclassic bridge animate " +
                           "audition xd incopy dreamweaver resolve gimp gimp-2.10 gimp-3 gimp-3.0 inkscape krita paintdotnet " +
                           "mspaint photo designer publisher coreldrw clipstudiopaint sai2 aseprite pencil2d " +
                           "blender unity unreal unrealeditor godot maya 3dsmax zbrush houdini cinema4d substance " +
                           "audacity reaper fl ableton cubase studioone bitwig obs streamlabs camtasia kdenlive shotcut " +
                           "handbrake vegas capcut davinci " +
                           "acad autocad sldworks fusion360 revit sketchup inventor freecad kicad eagle ltspice " +
                           "matlab rstudio rgui spyder jupyterlab mathematica tableau pbidesktop stata spss " +
                           "chatgpt claude copilot perplexity ollama lmstudio " +
                           "trello asana clickup todoist linear miro ticktick things calendar hxcalendarappimm " +
                           "anydesk teamviewer mstsc msrdc vmware vmplayer virtualbox virtualboxvm vmconnect parallels " +
                           "python pythonw java node winmergeu meld beyondcompare bcompare hxd arduino");
            Put(d, "Work", "code - insiders|docker desktop|unity hub|adobe premiere pro|android studio|github desktop|" +
                           "ableton live|microsoft teams classic|visual studio code");

            Put(d, "Entertainment", "spotify vlc mpc-hc mpc-be wmplayer itunes applemusic appletv potplayer potplayermini mpv " +
                                    "plex plexamp netflix twitch kodi foobar2000 winamp aimp musicbee tidal deezer disneyplus " +
                                    "primevideo stremio jellyfinmediaplayer crunchyroll audible kindle mediamonkey " +
                                    "music.ui video.ui zunemusic zunevideo microsoft.media.player youtube smplayer gom kmplayer " +
                                    "5kplayer clementine strawberry qobuz pocketcasts calibre");
            Put(d, "Entertainment", "plex media player|amazon music|youtube music|apple music|prime video|apple tv");

            Put(d, "Games", "steam steamwebhelper epicgameslauncher galaxyclient battle.net riotclientservices riotclientux ea " +
                            "eadesktop origin ubisoftconnect upc xboxapp xboxpcapp gamebar minecraft minecraftlauncher " +
                            "minecraft.windows javaw leagueclient leagueclientux valorant cs2 csgo dota2 robloxplayerbeta " +
                            "robloxstudiobeta gta5 gtav rdr2 eldenring overwatch wow wowclassic hearthstone rocketleague " +
                            "r5apex tslgame genshinimpact starrail zenlesszonezero osu! lunarclient tlauncher curseforge " +
                            "overwolf itch playnite heroic bluestacks hd-player ldplayer dnplayer nox retroarch dolphin pcsx2 " +
                            "pcsx2-qt rpcs3 yuzu ryujinx cemu ppsspp ppssppwindows duckstation xenia mgba geforcenow parsecd " +
                            "moonlight steamlink modrinth prismlauncher multimc lutris vortex fortnite diablo starcraft " +
                            "terraria stardew factorio rimworld celeste hades cyberpunk2077 witcher3 skyrimse fallout4 " +
                            "bg3 bg3_dx11 destiny2 warframe pathofexile tf2 hl2 rust dayz arma3 eu4 hoi4 ck3 stellaris " +
                            "civilizationvi sims4 ts4 fifa nba2k osu solitaire");
            Put(d, "Games", "league of legends|rockstar games launcher|gog galaxy|world of warcraft|path of exile|" +
                            "microsoft solitaire collection|ea app");

            Put(d, "System", "explorer taskmgr systemsettings control mmc regedit searchhost searchapp startmenuexperiencehost " +
                             "shellexperiencehost applicationframehost lockapp logonui dwm conhost openwith msiexec dllhost " +
                             "rundll32 consent credentialuihost textinputhost snippingtool screenclippinghost screensketch " +
                             "calculatorapp calc securityhealthhost perfmon resmon eventvwr cleanmgr dfrgui sndvol magnify " +
                             "osk charmap winver msinfo32 devicemanager pickerhost widgets useroobebroker " +
                             "nvcplui nvcontainer radeonsoftware rtkuwp lghub icue synapse3 armourycrate ghub " +
                             "7zfm 7zg winrar winzip peazip bandizip everything powertoys powertoys.settings sharex greenshot " +
                             "lightshot onedrive dropbox googledrivefs megasync keepass keepassxc 1password bitwarden " +
                             "processhacker systeminformer procexp procmon autoruns hwinfo hwmonitor cpuz gpu-z " +
                             "msiafterburner rtss crystaldiskinfo crystaldiskmark windirstat wiztree treesizefree " +
                             "qbittorrent utorrent bittorrent transmission-qt deluge rufus balenaetcher ccleaner " +
                             "revouninstaller photos microsoft.photos irfanview i_view imageglass honeyview nomacs " +
                             "files totalcmd doublecmd directoryopus autohotkey autohotkeyu flux rainmeter " +
                             "nordvpn expressvpn protonvpn mullvad wireguard openvpn-gui tailscale-ipn msmpeng " +
                             "timetracker timetrackersetup");

            // ---- more of the programs people use, by kind (a stem listed twice fails the tests: Put throws)
            Put(d, "Browsing", "slimjet falkon qutebrowser ladybird mercury supermium catsxp ghostery safari avastbrowser avgbrowser " +
                               "ccleanerbrowser 360chrome 360se sogouexplorer qqbrowser ucbrowser liebao 2345explorer kmeleon " +
                               "otter-browser basilisk mypal netsurf lunascape sizzy polypane wavebox iridium");
            Put(d, "Social", "ringcentral gotomeeting g2mlauncher bluejeans chime mattermost rocket.chat zulip wire keybase pidgin " +
                             "hexchat mirc quassel facebook instagram tiktok twitter reddit linkedin lark feishu dingtalk wxwork " +
                             "wecom zalo icq trillian webcord armcord legcord dorion ripcord abaddon nheko fluffychat schildichat " +
                             "cinny ayugram 64gram kotatogram unigram ciscojabber ciscowebexstart whatsapp.root ventrilo " +
                             "googlechat mastodon bluesky pumble flock chanty ryver");
            Put(d, "Social", "ringcentral meetings|");
            Put(d, "Entertainment", "jellyfin emby embytheater mpvnet mpc-qt celluloid haruna bsplayer realplay quicktimeplayer " +
                                    "popcorntime freetube nuclear spotube ytmdesktop cider soundcloud audacious deadbeef dopamine " +
                                    "roon amazonmusic pandora iheartradio tunein libby kobo digitaleditions comicrack cdisplayex " +
                                    "yacreader mixxx virtualdj rekordbox traktor serato djay funimation hulu mpcstar daumpotplayer " +
                                    "wallpaper lively");
            Put(d, "Entertainment", "youtube music desktop app|amazon prime video|apple podcasts");
            Put(d, "Games", "playnite.desktopapp playnite.fullscreenapp launchbox bigbox oculusclient jagexlauncher osclient rs2client " +
                            "runelite fortniteclient-win64-shipping valorant-win64-shipping cod modernwarfare blackops6 bf2042 bf1 bfv " +
                            "sekiro darksoulsiii darksoulsremastered ffxiv ffxiv_dx11 lostark newworld blackdesert gw2 eso swtor " +
                            "lotroclient maplestory palworld-win64-shipping helldivers2 starfield re2 re3 re4 re7 re8 " +
                            "monsterhunterworld monsterhunterrise monsterhunterwilds deadbydaylight-win64-shipping rainbowsix " +
                            "rainbowsix_vulkan rainbowsix_be fallguys_client phasmophobia valheim factorygame-win64-shipping " +
                            "subnautica nms eurotrucks2 amtrucks flightsimulator flightsimulator2024 acs ac2-win64-shipping " +
                            "forzahorizon5 forzahorizon4 forzamotorsport iracingsim64dx11 sc2 heroesofthestorm smite paladins aces " +
                            "worldoftanks worldofwarships exefile yuanshen bh3 nikke geometrydash hollow_knight cuphead deadcells " +
                            "undertale deltarune vampiresurvivors balatro slaythespire hades2 noita isaac-ng oxygennotincluded " +
                            "dspgame cities cities2 anno1800 aoe2de_s reliccardinal warhammer3 victoria3 planetcoaster planetzoo " +
                            "ksp ksp2 beamng.drive gmod left4dead2 portal2 tf_win project8 fallout76 fallout3 falloutnv tesv " +
                            "oblivion morrowind bannerlord sotgame pathofexile_x64steam pathofexilesteam pathofexile2 lastepoch " +
                            "grimdawn rimworldwin repo schedulei hytale vintagestory " +
                            "xemu flycast redream mame snes9x project64 desmume melonds citra citra-qt lime3ds azahar suyu sudachi " +
                            "vita3k shadps4 xenia_canary bsnes ares mesen fceux nestopia visualboyadvance-m epsxe " +
                            "duckstation-qt-x64-releaseltcg");
            Put(d, "Games", "stardew valley|among us|lethal company|risk of rain 2|diablo iv|diablo iii");
            Put(d, "Work", "trae kiro void positron lapce hx micro geany brackets komodo codeblocks devcpp qtcreator kdevelop lazarus " +
                           "bds appcode aqua writerside toad dbvis mongodbcompass robo3t studio3t redisinsight sqlyog bruno " +
                           "hoppscotch httpie soapui jmeter charles proxyman burpsuite ghidra ida x64dbg x32dbg ollydbg dnspy " +
                           "ilspy dotpeek windbg microsoft.notes stickynotes freemind mindmanager draw.io lucidchart smartdraw " +
                           "yed anytype affine appflowy simplenote trilium zettlr marktext ghostwriter remnote xournalpp " +
                           "texmaker texstudio texworks lyx desktopeditors textmaker planmaker presentations hwp mailbird " +
                           "postbox betterbird bluemail tutanota pdfgear nitropdf pdfelement pdf24 pdfsam drawboardpdf canva " +
                           "framer penpot lunacy painter artrage rebelle medibangpaintpro firealpaca darktable rawtherapee digikam " +
                           "captureone dxo.photolab modo rhino cnext xtop ugraf meshmixer cura ultimaker-cura prusa-slicer " +
                           "prusaslicer bambustudio orcaslicer superslicer lychee chitubox vectorworks archicad lumion twinmotion " +
                           "3dcoat marvelousdesigner magicavoxel vroidstudio spine protools ocenaudio wavelab musescore musescore4 " +
                           "sibelius finale dorico guitarpro guitarpro7 guitarpro8 tuxguitar lmms ardour renoise openshot " +
                           "openshot-qt olive-editor lightworks filmora powerdirector pdr clipchamp avidemux losslesscut fusion " +
                           "nuke xsplit.core snagit snagiteditor loom bandicam screenpresso screentogif storageexplorer lens " +
                           "rustdesk remotedesktopmanager royalts mremoteng termius xshell securecrt vncviewer tvnviewer basecamp " +
                           "wrike smartsheet airtable projectlibre ganttproject clockify toggltrack jan gpt4all msty anythingllm " +
                           "stabilitymatrix octave octave-gui wscilab maplew mathcad prism jmp minitab mtb eviews qgis qgis-bin " +
                           "arcgispro arcmap googleearth geogebra labview multisim easyeda fritzing stm32cubeide gnucash qbw32 " +
                           "tradingview thinkorswim ninjatrader deepl poedit omegat cubase12 cubase13 cubase14 mobaxterm_personal");
            Put(d, "Work", "proton mail|tuta mail|beekeeper studio|another redis desktop manager|luminar neo|lm studio|" +
                           "izotope rx 11 audio editor|notion calendar");
            Put(d, "System", "msedgewebview2 searchui cortana quickassist securityhealthsystray sechealthui ctfmon fontview " +
                             "windowscamera igcc arccontrol amdrsserv steelseriesgg steelseriesengine openrgb signalrgb wootility " +
                             "listary wox flow.launcher keypirinha fluentsearch ditto clipboardfusion displayfusion translucenttb " +
                             "startallback start11 twinkletray monitorian eartrumpet soundswitch voicemeeter voicemeeterpro " +
                             "voicemeeter8 fxsound onecommander xyplorer q-dir explorer++ freecommander icloud icloudhome " +
                             "nextcloud owncloud syncthing synctrayzor pcloud dashlane lastpass nordpass enpass roboform surfshark " +
                             "windscribe cyberghost pia-client hotspotshield zerotier mbam avastui avgui avpui egui idman fdm " +
                             "jdownloader2 motrix bleachbit bcuninstaller revouninpro aida occt furmark 3dmark cinebench prime95 " +
                             "speccy openhardwaremonitor librehardwaremonitor fancontrol throttlestop samsungmagician reflect " +
                             "partitionwizard diskgenius scrcpy 3utools nanazip tcpview vmmap rammap supportassist wisecare365 " +
                             "driverbooster smartswitchpc");
            Put(d, "System", "nvidia app|nvidia share|nvidia geforce experience|nvidia broadcast|core temp|amd ryzen master|" +
                             "razer synapse|nzxt cam|proton pass");
            return d;
        }

        /// <summary>Whole words (of the publisher's name, the program file or its folders) that say what an app is.</summary>
        static Dictionary<string, string> BuildWords()
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            Put(d, "System", "setup installer install uninstall uninstaller updater update driver drivers panel settings " +
                             "config configuration configurator utility utilities manager service services antivirus defender " +
                             "security firewall vpn backup cleaner diagnostic diagnostics firmware bios troubleshooter " +
                             "nvidia amd intel realtek logitech razer corsair steelseries asus gigabyte lenovo dell " +
                             "archiver unzip zip benchmark sysinternals nirsoft wizard helper crash crashreporter " +
                             "screenshot clipboard torrent sync cloud printer scanner bluetooth wifi");
            Put(d, "Games", "game games gaming launcher steam steamapps valve riot blizzard ubisoft rockstar bethesda shipping " +
                            "emulator gog roblox minecraft mojang nintendo playstation xbox arcade multiplayer rpg mmo " +
                            "tycoon simulator");
            Put(d, "Social", "chat messenger messaging meet meeting meetings conference voip forum " +
                             "discord slack telegram whatsapp skype zoom teams viber wechat teamspeak");
            Put(d, "Entertainment", "player music video videos movie movies tv media radio podcast podcasts streaming anime " +
                                    "manga comics ebook ebooks karaoke spotify netflix twitch youtube vlc itunes plex kodi " +
                                    "deezer tidal audible kindle");
            Put(d, "Browsing", "browser chrome chromium firefox vivaldi");
            Put(d, "Work", "studio editor office ide sql database git terminal console shell pdf cad compiler debugger " +
                           "developer dev sdk writer spreadsheet notes mail email code coding designer design draw paint " +
                           "jetbrains adobe autodesk affinity corel sketch libreoffice openoffice obsidian notion blender " +
                           "photoshop unity unreal notebook latex tex markdown wiki " +
                           "translator dictionary accounting invoice finance bank tax crm erp project planner tasks todo " +
                           "remote ssh ftp api docker kubernetes python java nodejs rust golang");
            return d;
        }
    }
}
