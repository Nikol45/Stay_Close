using System.Text;
using StayClose.Game.Core;
using StayClose.Game.Data;
using StayClose.Game.Den;
using StayClose.Game.Hunter;
using StayClose.Game.Player;
using StayClose.Game.Story;
using UnityEngine;

namespace StayClose.Game.UI
{
    internal static class QuestGuidance
    {
        internal static string Describe(WeekTask task, StoryController story, PlayerHunt hunt)
        {
            if (task.Goal == TaskGoal.StockDen)
            {
                string note = story.MealValueNote;
                return $"?{task.Description}"
                    + $"\nPriprav dosť jedla. Ráta sa jedlo v sklade aj v oboch papuliach. {story.QuestFoodCount}/{task.RequiredFood}"
                    + (note.Length > 0 ? "\n?" + note : string.Empty);
            }

            switch (task.Id)
            {
                case StoryController.FirstHuntTask:
                    return DescribeHunt(story, hunt);
                case StoryController.CabinTask:
                    if (story.CubIsFollowing)
                        return "+Stlač [R] mimo brlohu a privolaj mláďa.\nPríď s mláďaťom k chatke.\n!Kompas ti môže pomôcť chatku nájsť.\n?Pozor na pasce.";
                    return story.IsEventCompleted(StoryController.CabinCallStep)
                        ? "+Stlač [R] mimo brlohu a privolaj mláďa.\nMláďa sa zastavilo. Stlač [R] a zavolaj ho znova."
                        : "Stlač [R] mimo brlohu a privolaj mláďa.";
                case "Week2_CubFollow":
                    string callRangeHint = story.CubCallRangeHint;
                    return callRangeHint == null ? task.Description : task.Description + "\n?" + callRangeHint;
                case StoryController.FeedCubTask:
                    bool hunted = story.IsEventCompleted(StoryController.FeedCubHuntStep);
                    return hunted ? "+Ulov niečo pre mláďa.\nNakŕm mláďa." : "Ulov niečo pre mláďa.";
                case StoryController.UpgradeDenTask:
                    string upgrade = story.FindUpgradeName(task.DenUpgrade);
                    string build = upgrade == null ? task.Description : $"Vráť sa do brlohu a postav vylepšenie {upgrade}.";
                    // after building, the step is checked and a remark may follow before the task is done
                    if (!story.UpgradeStepDone) return build;
                    return "+" + build + (story.UpgradeRemark != null ? "\n?" + story.UpgradeRemark : string.Empty);
                case StoryController.CollectMaterialsTask:
                    return DescribeMaterials(task, story);
                case StoryController.SneakTask:
                    const string distract = "Drž [Q], namier, kam má mláďa ísť, a po pustení odláka poľovníka.";
                    return story.IsEventCompleted(StoryController.DistractionStep)
                        ? "+" + distract + "\nUlov sliepku v ohrade."
                        : distract + "\n?O mláďa sa neboj, poľovník mu neublíži.";
                case HunterLoot.StealObjectiveId:
                    return DescribeTheft(story);
                case StormJourney.ReturnToDen:
                    string back = story.CubCameAlong
                        ? "Vráť sa s mláďaťom skôr, než búrka zosilnie." : task.Description;
                    return HunterLoot.IsLootOnGround ? "Zober korisť zo zeme." : back;
                default:
                    return task.Description;
            }
        }

        private static string DescribeTheft(StoryController story)
        {
            string steps = story.IsEventCompleted(HunterLoot.FirstPortionEventId)
                ? "+Ukradni prvú polovicu koristi.\nUkradni druhú polovicu koristi. (1/2)"
                : "Ukradni korisť na rohu chatky. (0/2)";
            if (!story.IsEventCompleted(StoryController.TheftArrivalStep))
                return steps + "\n!Nasleduj čuch [C]."
                    + "\n?Zvieratá z lesa odišli. Jediný možný úlovok je pri chatke poľovníka."
                    + "\n?Sliepky už nie sú dostupné, poľovník ich oplotil.";
            return steps + "\n!Keď poľovník chrápe, nepočuje ťa."
                + "\n!Keď nechrápe, počuje ťa kradnúť.";
        }

        private static string DescribeHunt(StoryController story, PlayerHunt hunt)
        {
            const string release = "Pusti [MouseRight] a skočíš.";
            const string aimAgain = "Znova podrž [MouseRight] a namier.";
            if (story.IsEventCompleted(StoryController.HuntReleaseStep))
                return "+" + release + "\n" + (story.IsEventCompleted(StoryController.HuntHideStep) ? "+" : "?")
                    + "Podrž [Ctrl] vo vysokej tráve a skry sa pred korisťou.\nUlov zviera."
                    + (story.ShowsScentHint
                        ? "\n" + (story.ScentHintUsed ? "+" : "") + "Nezabudni, že môžeš použiť čuch a nájsť tak korisť."
                        : string.Empty);

            bool aimed = story.IsEventCompleted(StoryController.HuntAimStep);
            bool scrolled = story.IsEventCompleted(StoryController.HuntWheelStep);
            string text = (aimed ? "+" : "") + "Podrž [MouseRight] a namier.";
            if (aimed)
                text += "\n" + (scrolled ? "+" : "") + "Otáčaj kolieskom myši [MouseWheel] a posuň krúžok.";
            if (!scrolled) return text;
            if (hunt != null && !hunt.IsAiming()) return text + "\n" + aimAgain;
            return text + "\n" + release;
        }

        // where the upgrade materials lie in the world
        private static string WhereToFind(ItemData item) => item.Id switch
        {
            "Twig" => "Vetvičky v lese.",
            "DryGrass" => "Suchá tráva na lúke.",
            "FlatStone" => "Ploché kamene pri jazierkach.",
            _ => null
        };

        private static string DescribeMaterials(WeekTask task, StoryController story)
        {
            string hints = (story.MaterialScentHintDone ? "+" : "!") + "Pri hľadaní ti pomôže čuch [C].";
            if (story.ShowsMaterialCompass)
                hints += "\n" + (story.MaterialCompassHintDone ? "+" : "!") + "Kompas ti pomôže nájsť lúku.";

            DenUpgrades upgrades = story.QuestDenUpgrades;
            if (upgrades == null) return task.Description + "\n" + hints;
            foreach (UpgradeData recipe in upgrades.Recipes)
            {
                if (recipe == null || recipe.DenUpgrade != task.DenUpgrade) continue;
                var text = new StringBuilder();
                var places = new StringBuilder();
                foreach (var requirement in DenUpgrades.GetRequiredMaterials(recipe))
                {
                    if (requirement.Key == null) continue;
                    long count = upgrades.CountCollected(recipe.DenUpgrade, requirement.Key);
                    if (text.Length > 0) text.AppendLine();
                    if (count >= requirement.Value) text.Append('+');
                    text.Append(requirement.Key.DisplayName).Append("  ")
                        .Append(System.Math.Min(count, requirement.Value)).Append('/').Append(requirement.Value);
                    string place = WhereToFind(requirement.Key);
                    if (place != null) places.Append(place).Append(' ');
                }
                if (text.Length > 0)
                    return $"?{places}\n{hints}\n{text}";
            }
            return task.Description + "\n" + hints;
        }
    }
}
