#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using StayClose.Game.Data;

namespace StayClose.Game.UI
{
    internal static class DebugConsoleCommands
    {
        private sealed class Command
        {
            public readonly string Name;
            public readonly string Topic;
            public readonly string Usage;
            public readonly string Description;
            public readonly string[] Options;

            public Command(string name, string topic, string usage, string description, params string[] options)
            {
                Name = name;
                Topic = topic;
                Usage = usage;
                Description = description;
                Options = options;
            }
        }

        private static readonly (string Id, string Title)[] Topics =
        {
            ("console", "Konzola"),
            ("items", "Inventár, loot a čerstvosť"),
            ("time", "Týždeň a čas"),
            ("travel", "Teleport"),
            ("fox", "Matka a potreby"),
            ("cub", "Mláďa"),
            ("hunting", "Lov, poľovník a pasce"),
            ("den", "Brloh a vylepšenia"),
            ("story", "Príbeh, kmeň a finále"),
            ("save", "Checkpointy a zlyhanie"),
            ("debug", "Diagnostika")
        };

        private static readonly Command[] Commands =
        {
            new Command("help", "console", "/help [téma | príkaz | all]", "Zobrazí prehľad alebo podrobnú nápovedu.", "@help"),
            new Command("clear", "console", "/clear", "Vymaže výstup aj históriu príkazov."),
            new Command("give", "items", "/give <predmet> [počet = 11] [inventory | storage]", "Pridá kusy do papule alebo skladu. Ak sa celá dávka nezmestí, nič nepridá.", "@items", "1 2 5 11", "inventory storage"),
            new Command("take", "items", "/take <predmet> [počet = 1] [inventory | storage]", "Odoberie určené kusy.", "@items", "1 2 5 11", "inventory storage"),
            new Command("clear-items", "items", "/clear-items <inventory | storage>", "Vyprázdni zvolený kontajner.", "inventory storage"),
            new Command("drop", "items", "/drop <predmet> [počet = 1]", "Vytvorí loot na zemi pred matkou.", "@items", "1 2 5 11"),
            new Command("freshness", "items", "/freshness <predmet> <0-100%> [inventory | storage]", "Nastaví čerstvosť vybraného druhu v kontajneri.", "@food", "5% 25% 50% 90% 100%", "inventory storage"),
            new Command("week", "time", "/week <1 | 2 | 3 | 4>", "Pripraví 1. až 4. týždeň.", "1 2 3 4"),
            new Command("time", "time", "/time <HH:MM>", "Nastaví hodinu a svetlo.", "06:00 12:00 18:00 22:00"),
            new Command("advance", "time", "/advance <trvanie>", "Posunie herný čas so započítaním potrieb a kazenia.", "10m 30m 1h 3h 24h"),
            new Command("clock", "time", "/clock <freeze | resume>", "Zastaví alebo obnoví herné hodiny.", "freeze resume"),
            new Command("tp", "travel", "/tp <cieľ>", "Home je pred brlohom, hunter je pri poľovníkovi a log je na brehu pred kmeňom. Back vráti predošlú pozíciu.", "back coop cub home hunter log pond"),
            new Command("set", "time", "/set <week | time | advance | clock | stats | refill | freeze | upgrade>", "Nastaví týždeň, čas, potreby alebo vylepšenia.", "cub fox", "@stats", "0 15 20 50 100"),
            new Command("items", "items", "/items <give | take | drop | freshness | clear | storage>", "Nástroje pre inventár, loot a sklad."),
            new Command("ai", "hunting", "/ai <hunter | alarm | trap>", "Nástroje pre poľovníka, poplach a pasce."),
            new Command("debug", "debug", "/debug <status | inspect | show | fly | fail>", "Diagnostika a testovanie zlyhania."),
            new Command("refill", "fox", "/refill <fox | cub | all>", "Doplní potreby vybraných postáv.", "all cub fox"),
            new Command("freeze", "fox", "/freeze <fox | cub> <on | off>", "Pozastaví alebo obnoví zmeny potrieb.", "cub fox", "off on"),
            new Command("cub", "cub", "/cub <home | stage> [štádium]", "Vráti mláďa domov alebo nastaví jeho štádium.", "home stage", "@stage"),
            new Command("spawn", "hunting", "/spawn <korisť> [počet = 1]", "Vytvorí živú korisť asi 10 m pred matkou, otočenú jej smerom.", "chicken frog mouse rabbit", "1 2 5"),
            new Command("hunter", "hunting", "/hunter <pause | resume>", "Pozastaví alebo obnoví správanie poľovníka.", "pause resume"),
            new Command("alarm", "hunting", "/alarm coop", "Spustí sliepací poplach.", "coop"),
            new Command("trap", "hunting", "/trap <arm | reset>", "Aktivuje alebo obnoví najbližšiu pascu.", "arm reset"),
            new Command("cooldowns", "debug", "/cooldowns reset", "Vynuluje čakanie na čuchanie a odlákanie poľovníka.", "reset"),
            new Command("storage", "den", "/storage <cooling | size> <hodnota>", "Nastaví chladenie alebo kapacitu skladu.", "cooling size", "@storage"),
            new Command("upgrade", "den", "/upgrade <vylepšenie>", "Sprístupní vybrané vylepšenie.", "cooled-storage endurance larger-storage longer-leap quiet-step soft-bed"),
            new Command("story", "story", "/story <steal | storm | bridge | ending>", "Spustí vybranú časť príbehu."),
            new Command("bridge", "story", "/bridge <start | midpoint | drop | jump>", "Start presunie obe líšky na breh počas búrky. Ostatné voľby spustia vybranú fázu prechodu.", "drop jump midpoint start"),
            new Command("ending", "story", "/ending play", "Spustí záverečnú rozlúčku.", "play"),
            new Command("checkpoint", "save", "/checkpoint <save | load>", "Uloží alebo obnoví samostatný debug checkpoint.", "load save"),
            new Command("fail", "save", "/fail <fox | cub>", "Spustí zlyhanie pre vybranú postavu.", "cub fox"),
            new Command("inspect", "debug", "/inspect target", "Vypíše objekt v zameriavači.", "target"),
            new Command("status", "debug", "/status <cieľ>", "Vypíše stav vybranej postavy, systému alebo kontajnera.", "bridge clock cub fox hunter inventory storage"),
            new Command("show", "debug", "/show <vrstva> [on | off]", "Zobrazí diagnostickú vrstvu alebo počítadlo FPS.", "fps nav scent vision", "off on"),
            new Command("fly", "debug", "/fly <on | off>", "Zapne alebo vypne let Creative Mode.", "off on")
        };

        private static readonly string[] RootCommands =
            Split("ai checkpoint clear cooldowns cub debug items set spawn story tp");

        private static string[] Subcommands(string group) => group switch
        {
            "set" => Split("week time advance clock stats refill freeze upgrade"),
            "items" => Split("give take drop freshness clear storage"),
            "ai" => Split("hunter alarm trap"),
            "debug" => Split("status inspect show fly fail"),
            "story" => Split("steal storm bridge ending"),
            _ => Array.Empty<string>()
        };

        internal static string ResolveSubcommand(string group, string action)
        {
            if (!Subcommands(group).Contains(action)) return null;
            if (group == "items" && action == "clear") return "clear-items";
            if (group == "set" && action == "stats") return "set";
            return action;
        }

        public static string Usage(string token) => Find(token)?.Usage ?? "Tab doplní návrh, /help zobrazí témy";

        public static string Usage(string[] completed, string token) =>
            completed.Length > 1 ? SubcommandUsage(token.TrimStart('/').ToLowerInvariant(), completed[1].ToLowerInvariant())
                : Usage(token);

        private static string SubcommandUsage(string group, string action)
        {
            string command = ResolveSubcommand(group, action);
            if (command == null) return Usage(group);
            if (group == "story" && action is "steal" or "storm" or "ending") return $"/story {action}";
            if (group == "set" && action == "stats") return "/set stats <fox | cub> <potreba> <hodnota>";
            return $"/{group} {action}" + Usage(command).Substring(command.Length + 1);
        }

        public static bool IsKnown(string token) => Find(token) != null;

        public static IEnumerable<string> Suggest(string[] completed, string prefix, GameConfig config)
        {
            if (completed.Length == 0)
                return Filter(RootCommands.Select(command => prefix.StartsWith("/") || prefix.Length == 0
                    ? "/" + command : command), prefix);

            string group = completed[0].TrimStart('/').ToLowerInvariant();
            if (completed.Length == 1 && Subcommands(group).Length > 0) return Filter(Subcommands(group), prefix);
            int argument = completed.Length - 1;
            string action = completed.Length > 1 ? completed[1].ToLowerInvariant() : null;
            string commandName = ResolveSubcommand(group, action);
            if (group == "story" && action is "steal" or "storm" or "ending") return Array.Empty<string>();
            if (commandName != null) argument--;
            Command entry = Find(commandName ?? group);
            if (entry == null || argument >= entry.Options.Length)
                return Array.Empty<string>();

            string option = entry.Options[argument];
            string value = completed[completed.Length - 1].ToLowerInvariant();
            IEnumerable<string> values = option switch
            {
                "@help" => HelpOptions(prefix),
                "@items" => ItemNames(config, false),
                "@food" => ItemNames(config, true),
                "@stats" => value == "fox" ? Split("health hunger rest stamina thirst") : Split("health hunger thirst"),
                "@stage" => value == "stage" ? Split("companion newborn water-trips weaning") : Array.Empty<string>(),
                "@storage" => value == "size" ? Split("4 8") : Split("off on"),
                _ => Split(option)
            };
            var matches = Filter(values, prefix);
            return prefix.Length == 0 && IsOptional(entry.Name, argument)
                ? matches.Prepend(string.Empty)
                : matches;
        }

        private static bool IsOptional(string command, int argument) => command switch
        {
            "help" => argument == 0,
            "give" or "take" => argument is 1 or 2,
            "drop" or "spawn" or "show" => argument == 1,
            "freshness" => argument == 2,
            _ => false
        };

        public static string SuggestionDescription(string[] completed, string word)
        {
            if (completed.Length == 0) return Find(word)?.Description ?? string.Empty;

            string group = completed[0].TrimStart('/').ToLowerInvariant();
            if (completed.Length == 1 && ResolveSubcommand(group, word) is string command)
                return SubcommandDescription(group, word, command);

            switch (group)
            {
                case "help":
                    if (word == "all") return "Všetky príkazy";
                    return Array.Find(Topics, topic => topic.Id == word).Title
                        ?? Find(word)?.Description ?? string.Empty;
                case "tp":
                    return word switch
                    {
                        "back" => "Predošlá pozícia",
                        "coop" => "Kurín",
                        "cub" => "Mláďa",
                        "home" => "Vchod do brloha",
                        "hunter" => "Bezpečný bod pri poľovníkovi",
                        "log" => "Breh pred spadnutým kmeňom",
                        "pond" => "Jazierko",
                        _ => string.Empty
                    };
                default:
                    return string.Empty;
            }
        }

        private static string SubcommandDescription(string group, string action, string command) => (group, action) switch
        {
            ("story", "steal") => "4. týždeň. Postaví matku pri visiace mäso pred krádežou.",
            ("story", "storm") => "4. týždeň, 22:00. Zobudenie pri brlohu po krádeži.",
            ("story", "ending") => "Spustí záverečnú rozlúčku.",
            ("set", "stats") => "Nastaví potrebu matky alebo mláďaťa.",
            _ => Find(command)?.Description ?? string.Empty
        };

        public static string Help(string query)
        {
            query = query.Trim().ToLowerInvariant();
            if (query.Length == 0)
            {
                var overview = new StringBuilder("NÁPOVEDA\n/set week 4   Nastav 4. týždeň\n/set time 22:00   Nastav čas\n/story steal   Začni pri krádeži mäsa\n\n");
                foreach (var topic in Topics)
                    overview.AppendLine($"/help {topic.Id}   {topic.Title}");
                return overview.Append("/help all   Všetky príkazy\n/help /tp   Detail príkazu").ToString();
            }

            var result = new StringBuilder();
            foreach (var topic in Topics.Where(topic => query == "all" || query == topic.Id))
            {
                if (result.Length > 0) result.AppendLine();
                result.AppendLine(topic.Title.ToUpperInvariant());
                foreach (Command entry in Commands.Where(entry => entry.Topic == topic.Id && (RootCommands.Contains(entry.Name) || entry.Name == "help")).OrderBy(entry => entry.Name))
                    result.AppendLine(Describe(entry));
                if (topic.Id == "cub")
                    result.AppendLine("/set stats cub <potreba> <hodnota>   Potreby mláďaťa");
                if (topic.Id == "den")
                    result.AppendLine("/items storage <cooling | size> <hodnota>   Nastavenia skladu\n/set upgrade <vylepšenie>   Vylepšenia");
                if (topic.Id == "fox")
                    result.AppendLine("/set stats fox <potreba> <hodnota>   Potreby matky\n/set refill fox   Doplnenie potrieb\n/set freeze fox <on | off>   Pozastavenie zmien");
                if (topic.Id == "save")
                    result.AppendLine("/debug fail <fox | cub>   Test zlyhania");
            }
            if (result.Length > 0) return result.ToString().TrimEnd();

            string[] words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 2 && ResolveSubcommand(words[0].TrimStart('/'), words[1]) is string action)
                return SubcommandUsage(words[0].TrimStart('/'), words[1]) + "\n  " + SubcommandDescription(words[0].TrimStart('/'), words[1], action);
            Command command = Find(query);
            return command != null ? Describe(command) : "Táto téma alebo príkaz neexistuje. Témy nájdeš cez /help.";
        }

        private static string Describe(Command entry)
        {
            var description = new StringBuilder($"{entry.Usage}\n  {entry.Description}");
            foreach (string action in Subcommands(entry.Name))
                description.AppendLine().Append(SubcommandUsage(entry.Name, action)).Append("\n  ")
                    .Append(SubcommandDescription(entry.Name, action, ResolveSubcommand(entry.Name, action)));
            return description.ToString();
        }

        private static IEnumerable<string> HelpOptions(string prefix)
        {
            if (prefix.Length == 0) return Topics.Select(topic => topic.Id).Append("all");
            if (prefix.StartsWith("/")) return RootCommands.Select(command => "/" + command);
            return Topics.Select(topic => topic.Id).Concat(RootCommands).Append("all");
        }

        private static IEnumerable<string> ItemNames(GameConfig config, bool foodOnly)
        {
            if (config == null) return Array.Empty<string>();

            return config.RegisteredItems.Where(item => item != null && (!foodOnly || item.IsEdible))
                .Select(item => Regex.Replace(item.Id, "([a-z0-9])([A-Z])", "$1-$2").ToLowerInvariant());
        }

        private static IEnumerable<string> Filter(IEnumerable<string> values, string prefix) =>
            values.Where(value => value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(value => value, StringComparer.OrdinalIgnoreCase);

        private static string[] Split(string options) => options.Split(' ');

        private static Command Find(string token) => Array.Find(Commands, command =>
            command.Name.Equals(token.TrimStart('/'), StringComparison.OrdinalIgnoreCase));
    }
}
#endif
