#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using StayClose.Game.Data;

namespace StayClose.Game.UI
{
    // Commands are listed in the order the console suggests them, the most used first.
    // A name with a space ("item take") belongs to a group shown under its first word.
    internal static class DebugConsoleCommands
    {
        private sealed class Command
        {
            public readonly string Name;
            public readonly string Usage;
            public readonly string Description;
            public readonly string[] Options;

            public Command(string name, string usage, string description, params string[] options)
            {
                Name = name;
                Usage = usage;
                Description = description;
                Options = options;
            }
        }

        private static readonly Command[] Commands =
        {
            new Command("give", "give <predmet> [počet = 1] [inventory | storage]", "Pridá predmet do papule alebo skladu.", "@items", "", "inventory storage"),
            new Command("bridge", "bridge <start | mid | jump>", "Roklina: breh pred kmeňom, stred kmeňa alebo odraz.", "start mid jump"),
            new Command("story", "story <cabin | steal | storm>", "4. týždeň: príchod ku chatke, pri mäse alebo zobudenie v búrke.", "cabin steal storm"),
            new Command("week", "week <1 | 2 | 3 | 4>", "Nastaví týždeň a ráno 6:00.", "1 2 3 4"),
            new Command("time", "time <HH:MM>", "Nastaví hodinu a svetlo.", "06:00 12:00 18:00 22:00"),
            new Command("tp", "tp <cieľ>", "Teleport k cieľu. Back vráti predošlú pozíciu.", "home cub log pond coop hunter back"),
            new Command("refill", "refill [all | fox | cub]", "Doplní potreby.", "all fox cub"),
            new Command("fly", "fly <on | off>", "Zapne alebo vypne let.", "on off"),
            new Command("cub", "cub <home | stage <štádium>>", "Vráti mláďa domov alebo nastaví jeho štádium.", "home stage", "@stage"),
            new Command("spawn", "spawn <korisť> [počet = 1]", "Vytvorí korisť asi 10 m pred matkou.", "mouse rabbit chicken frog", ""),
            new Command("upgrade", "upgrade <vylepšenie>", "Odomkne vylepšenie.", "endurance longer-leap quiet-step larger-storage cooled-storage soft-bed"),
            new Command("stat", "stat <fox | cub> <potreba> <hodnota>", "Nastaví potrebu matky alebo mláďaťa.", "fox cub", "@stats", "0 20 50 100"),
            new Command("status", "status <cieľ>", "Vypíše stav postavy alebo kontajnera.", "fox cub inventory storage hunter bridge"),
            new Command("checkpoint", "checkpoint <save | load>", "Debug checkpoint v pamäti.", "save load"),
            new Command("item take", "item take <predmet> [počet = 1] [inventory | storage]", "Odoberie kusy.", "@items", "", "inventory storage"),
            new Command("item drop", "item drop <predmet> [počet = 1]", "Položí loot pred matku.", "@items", ""),
            new Command("item freshness", "item freshness <predmet> <0-100%> [inventory | storage]", "Nastaví čerstvosť potravy.", "@food", "5% 25% 50% 100%", "inventory storage"),
            new Command("item clear", "item clear <inventory | storage>", "Vyprázdni kontajner.", "inventory storage"),
            new Command("ai hunter", "ai hunter <pause | resume>", "Pozastaví alebo obnoví poľovníka.", "pause resume"),
            new Command("ai alarm", "ai alarm", "Spustí sliepací poplach."),
            new Command("ai trap", "ai trap", "Obnoví najbližšiu pascu."),
            new Command("debug show", "debug show <fps | nav | scent | vision> [on | off]", "Diagnostická vrstva.", "fps nav scent vision", "on off"),
            new Command("debug inspect", "debug inspect", "Vypíše objekt v zameriavači."),
            new Command("debug fail", "debug fail <fox | cub>", "Spustí zlyhanie.", "fox cub"),
            new Command("debug freeze", "debug freeze <fox | cub> <on | off>", "Zastaví zmeny potrieb.", "fox cub", "on off"),
            new Command("debug cooldowns", "debug cooldowns", "Vynuluje čuchanie a odlákanie."),
            new Command("debug clock", "debug clock <freeze | resume>", "Zastaví alebo obnoví hodiny.", "freeze resume"),
            new Command("debug advance", "debug advance <trvanie>", "Posunie čas aj s potrebami a kazením.", "10m 30m 1h 3h"),
            new Command("help", "help [príkaz]", "Zoznam príkazov alebo detail.", "@help"),
            new Command("clear", "clear", "Vymaže výstup a históriu.")
        };

        private static readonly Dictionary<string, string> Groups = new Dictionary<string, string>
        {
            ["item"] = "take, drop, freshness, clear",
            ["ai"] = "hunter, alarm, trap",
            ["debug"] = "show, inspect, fail, freeze, cooldowns, clock, advance"
        };

        // "/" at the start is optional.
        private static string Plain(string word) => word.TrimStart('/').ToLowerInvariant();

        private static IEnumerable<string> RootWords => Commands.Select(command => command.Name.Split(' ')[0]).Distinct();

        private static Command Find(string name) => Array.Find(Commands, command => command.Name == name);

        // Splits typed words into a command and its arguments; null when the command is unknown.
        internal static string Resolve(string[] words, out string[] arguments)
        {
            arguments = Array.Empty<string>();
            if (words.Length == 0) return null;
            string first = Plain(words[0]);
            if (Groups.ContainsKey(first))
            {
                if (words.Length < 2 || Find(first + " " + words[1].ToLowerInvariant()) == null) return null;
                arguments = words.Skip(2).ToArray();
                return first + " " + words[1].ToLowerInvariant();
            }
            arguments = words.Skip(1).ToArray();
            return Find(first) != null ? first : null;
        }

        public static string Usage(string name) => Find(name)?.Usage ?? string.Empty;

        // A group typed without a valid action shows its actions.
        internal static string Unknown(string[] words) => words.Length > 0 && Groups.ContainsKey(Plain(words[0]))
            ? Hint(Array.Empty<string>(), words[0]) : "Neznámy príkaz. Zoznam zobrazí help.";

        public static string Hint(string[] completed, string token)
        {
            if (completed.Length == 0)
            {
                string word = Plain(token);
                return Groups.TryGetValue(word, out string group) ? $"{word} <{group.Replace(", ", " | ")}>"
                    : Find(word)?.Usage ?? "Tab doplní návrh, help zobrazí príkazy";
            }
            string name = Resolve(completed, out _);
            if (name != null) return Usage(name);
            string first = Plain(completed[0]);
            return Groups.TryGetValue(first, out string actions) ? $"{first} <{actions.Replace(", ", " | ")}>" : "Neznámy príkaz";
        }

        public static IEnumerable<string> Suggest(string[] completed, string prefix, GameConfig config)
        {
            if (completed.Length == 0)
            {
                bool slash = prefix.StartsWith("/");
                IEnumerable<string> words = prefix.Length == 0 ? RootWords.Where(word => word != "give") : RootWords;
                return Filter(words, Plain(prefix)).Select(word => slash ? "/" + word : word);
            }

            string first = Plain(completed[0]);
            if (completed.Length == 1 && Groups.ContainsKey(first))
                return Filter(Commands.Where(command => command.Name.StartsWith(first + " "))
                    .Select(command => command.Name.Substring(first.Length + 1)), prefix);

            string name = Resolve(completed, out string[] arguments);
            Command entry = name != null ? Find(name) : null;
            int index = arguments.Length;
            if (entry == null || index >= entry.Options.Length) return Array.Empty<string>();

            string previous = arguments.Length > 0 ? arguments[arguments.Length - 1].ToLowerInvariant() : string.Empty;
            IEnumerable<string> values = entry.Options[index] switch
            {
                "" => Array.Empty<string>(),
                "@help" => RootWords.Prepend("all"),
                "@items" => ItemNames(config, false),
                "@food" => ItemNames(config, true),
                "@stats" => previous == "fox" ? Split("hunger thirst health stamina rest") : Split("hunger thirst health"),
                "@stage" => previous == "stage" ? Split("newborn weaning water-trips companion") : Array.Empty<string>(),
                string options => Split(options)
            };
            var matches = Filter(values, prefix);
            // an empty row means the command can run without this argument
            return prefix.Length == 0 && IsOptional(name, index) ? matches.Prepend(string.Empty) : matches;
        }

        private static bool IsOptional(string command, int argument) => command switch
        {
            "help" or "refill" => argument == 0,
            "give" or "item take" => argument is 1 or 2,
            "item drop" or "spawn" or "debug show" => argument == 1,
            "item freshness" => argument == 2,
            _ => false
        };

        public static string SuggestionDescription(string[] completed, string word)
        {
            if (completed.Length == 0)
            {
                string plain = Plain(word);
                return Groups.TryGetValue(plain, out string group) ? group : Find(plain)?.Description ?? string.Empty;
            }

            string first = Plain(completed[0]);
            if (completed.Length == 1 && Groups.ContainsKey(first))
                return Find(first + " " + word)?.Description ?? string.Empty;

            return Resolve(completed, out _) switch
            {
                "help" => word == "all" ? "Všetky príkazy a hodnoty" : Groups.TryGetValue(word, out string actions) ? actions : Find(word)?.Description ?? string.Empty,
                "bridge" => word switch
                {
                    "start" => "Breh pred kmeňom",
                    "mid" => "Stred kmeňa",
                    "jump" => "Odraz na konci kmeňa",
                    _ => string.Empty
                },
                "story" => word switch
                {
                    "cabin" => "Cesta ku chatke, 6:00",
                    "steal" => "Pri visiacom mäse, 6:00",
                    "storm" => "Zobudenie pri brlohu, 22:00",
                    _ => string.Empty
                },
                "tp" => word switch
                {
                    "home" => "Vchod do brloha",
                    "cub" => "Mláďa",
                    "log" => "Breh pred kmeňom",
                    "pond" => "Najbližšie jazierko",
                    "coop" => "Kurín",
                    "hunter" => "Pri poľovníkovi",
                    "back" => "Predošlá pozícia",
                    _ => string.Empty
                },
                _ => string.Empty
            };
        }

        // help = short list, help all = every command with all its values, help <príkaz> = one command with values
        public static string Help(string query, GameConfig config)
        {
            query = Plain(query.Trim());
            if (query.Length == 0)
            {
                var all = new StringBuilder("PRÍKAZY  (lomka je nepovinná, help all vypíše aj všetky hodnoty)\n");
                foreach (Command command in Commands)
                    all.AppendLine($"{command.Usage}   {command.Description}");
                return all.ToString().TrimEnd();
            }

            if (query == "all")
                return "VŠETKY PRÍKAZY A HODNOTY\n" + string.Join("\n", Commands.Select(command => Detail(command, config)));
            if (Groups.ContainsKey(query))
                return string.Join("\n", Commands.Where(command => command.Name.StartsWith(query + " "))
                    .Select(command => Detail(command, config)));
            string name = Resolve(query.Split(' ', StringSplitOptions.RemoveEmptyEntries), out _);
            return name != null ? Detail(Find(name), config) : "Taký príkaz neexistuje. Zoznam zobrazí help.";
        }

        // Usage, description and the values of every argument that is not already listed in the usage.
        private static string Detail(Command command, GameConfig config)
        {
            var text = new StringBuilder($"{command.Usage}   {command.Description}");
            string[] parts = UsageParts(command);
            for (int index = 0; index < command.Options.Length; index++)
            {
                string option = command.Options[index];
                string part = index < parts.Length ? parts[index] : string.Empty;
                if (option.Length == 0 || option == "@help" || part.Contains('|')) continue;

                string label = part.Trim('<', '>', '[', ']').Split('=')[0].Trim();
                string values = option switch
                {
                    "@items" => List(ItemNames(config, false)),
                    "@food" => List(ItemNames(config, true)),
                    "@stats" => "fox " + List(Split("hunger thirst health stamina rest")) + "   cub " + List(Split("hunger thirst health")),
                    "@stage" => List(Split("newborn weaning water-trips companion")),
                    _ => List(Split(option))
                };
                if (option == "@stage") label = "štádium";
                text.Append($"\n     {label}: {values}");
            }
            return text.ToString();
        }

        private static string List(IEnumerable<string> values)
        {
            string joined = string.Join(", ", values);
            return joined.Length > 0 ? "{" + joined + "}" : "{nie je načítané}";
        }

        // "stat <fox | cub> <potreba> <hodnota>" -> "<fox | cub>", "<potreba>", "<hodnota>"
        private static string[] UsageParts(Command command)
        {
            string rest = command.Usage.Substring(command.Name.Length).Trim();
            var parts = new List<string>();
            int depth = 0, start = 0;
            for (int index = 0; index <= rest.Length; index++)
            {
                if (index == rest.Length || (rest[index] == ' ' && depth == 0))
                {
                    if (index > start) parts.Add(rest.Substring(start, index - start));
                    start = index + 1;
                    continue;
                }
                if (rest[index] is '<' or '[') depth++;
                else if (rest[index] is '>' or ']') depth--;
            }
            return parts.ToArray();
        }

        // Items keep the order from GameConfig, so the list stays the same every time.
        private static IEnumerable<string> ItemNames(GameConfig config, bool foodOnly)
        {
            if (config == null) return Array.Empty<string>();

            return config.RegisteredItems.Where(item => item != null && (!foodOnly || item.IsEdible))
                .Select(item => Regex.Replace(item.Id, "([a-z0-9])([A-Z])", "$1-$2").ToLowerInvariant());
        }

        private static IEnumerable<string> Filter(IEnumerable<string> values, string prefix) =>
            values.Where(value => value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase);

        private static string[] Split(string options) => options.Split(' ');
    }
}
#endif
