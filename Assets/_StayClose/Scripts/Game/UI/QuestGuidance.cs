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
                return $"Nalov dostatok koristi a odlož úlovok do skladu. {story.StoredFoodCount}/{task.RequiredFood}"
                    + (note.Length > 0 ? "\n?" + note : string.Empty) + $"\n?{task.Description}";
            }

            switch (task.Id)
            {
                case StoryController.FirstHuntTask:
                    return DescribeHunt(story, hunt);
                case StoryController.CabinTask:
                    if (story.CubIsFollowing)
                        return "+Stlač [R] mimo brlohu a privolaj mláďa.\nPríď s mláďaťom k chatke.\n?Pozor na pasce.";
                    return story.IsEventCompleted(StoryController.CabinCallStep)
                        ? "+Stlač [R] mimo brlohu a privolaj mláďa.\nStlač [R] a zavolaj mláďa späť."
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
                case "Week2_CollectMaterials":
                    return DescribeMaterials(task, story.QuestDenUpgrades);
                case HunterLoot.StealObjectiveId:
                    bool first = story.IsEventCompleted(HunterLoot.FirstPortionEventId);
                    return (first ? "+Ukradni prvú polovicu koristi.\nUkradni druhú polovicu koristi. (1/2)"
                        : "Ukradni korisť na rohu chatky, kým poľovník spí. (0/2)")
                        + "\n?Pozor, aby sa nezobudil.";
                case StormJourney.ReturnToDen:
                    string back = story.CubCameAlong
                        ? "Vráť sa s mláďaťom skôr, než búrka zosilnie." : task.Description;
                    return HunterLoot.IsLootOnGround ? "Zober korisť zo zeme." : back;
                default:
                    return task.Description;
            }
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
            if (story.IsEventCompleted(StoryController.HuntReleasePrompt)) return text + "\n" + release;
            return text;
        }

        // where the upgrade materials lie in the world
        private static string WhereToFind(ItemData item) => item.Id switch
        {
            "Twig" => "Vetvičky nájdeš v lese za brlohom.",
            "DryGrass" => "Suchú trávu nájdeš na lúke.",
            "FlatStone" => "Ploché kamene nájdeš pri jazierkach.",
            _ => null
        };

        private static string DescribeMaterials(WeekTask task, DenUpgrades upgrades)
        {
            if (upgrades == null) return task.Description;
            foreach (UpgradeData recipe in upgrades.Recipes)
            {
                if (recipe == null || recipe.DenUpgrade != task.DenUpgrade) continue;
                var text = new StringBuilder();
                var places = new StringBuilder();
                foreach (var requirement in DenUpgrades.GetRequiredMaterials(recipe))
                {
                    if (requirement.Key == null) continue;
                    long count = Mathf.Max(0, upgrades.CountAvailable(requirement.Key))
                        + (long)upgrades.GetContributed(recipe.DenUpgrade, requirement.Key);
                    if (text.Length > 0) text.AppendLine();
                    if (count >= requirement.Value) text.Append('+');
                    text.Append(requirement.Key.DisplayName).Append("  ")
                        .Append(System.Math.Min(count, requirement.Value)).Append('/').Append(requirement.Value);
                    string place = WhereToFind(requirement.Key);
                    if (place != null) places.Append(place).Append(' ');
                }
                if (text.Length > 0)
                    return text.Append("\n?").Append(places).Append("Pomôcť ti môže čuch.").ToString();
            }
            return task.Description;
        }
    }
}
