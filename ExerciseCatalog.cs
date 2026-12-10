// FitDesk Central - ready-made exercise names for the "Log workout" dialog (used by members and trainers).
// Body area -> muscle group -> exercise. People can still type any exercise name that is not in the list.

#nullable disable

using System;
using System.Collections.Generic;

namespace FitDeskCentral.Training
{
    internal static class ExerciseCatalog
    {
        public const string All = "All";

        public static readonly string[] Areas = { "Upper body", "Lower body", "Core", "Full body and cardio" };

        private static readonly Dictionary<string, List<KeyValuePair<string, string[]>>> Data = Build();

        private static Dictionary<string, List<KeyValuePair<string, string[]>>> Build()
        {
            var d = new Dictionary<string, List<KeyValuePair<string, string[]>>>();

            Add(d, "Upper body", "Chest", "Bench press", "Incline bench press", "Dumbbell chest press", "Push-ups", "Chest fly", "Cable crossover", "Chest dips");
            Add(d, "Upper body", "Back", "Pull-ups", "Chin-ups", "Lat pulldown", "Barbell row", "Dumbbell row", "Seated cable row", "T-bar row", "Back extension");
            Add(d, "Upper body", "Shoulders", "Overhead press", "Dumbbell shoulder press", "Arnold press", "Lateral raise", "Front raise", "Face pull", "Rear delt fly", "Shrugs");
            Add(d, "Upper body", "Arms", "Barbell curl", "Dumbbell curl", "Hammer curl", "Preacher curl", "Triceps pushdown", "Skull crushers", "Overhead triceps extension", "Triceps dips");

            Add(d, "Lower body", "Quads", "Squat", "Front squat", "Goblet squat", "Leg press", "Leg extension", "Lunges", "Walking lunges", "Bulgarian split squat", "Step-ups");
            Add(d, "Lower body", "Hamstrings and glutes", "Deadlift", "Romanian deadlift", "Hip thrust", "Glute bridge", "Leg curl", "Good morning", "Cable kickback");
            Add(d, "Lower body", "Calves", "Standing calf raise", "Seated calf raise", "Donkey calf raise");

            Add(d, "Core", "Abs", "Plank", "Crunches", "Sit-ups", "Leg raises", "Hanging knee raise", "Cable crunch", "Ab wheel rollout", "Mountain climbers");
            Add(d, "Core", "Obliques and lower back", "Side plank", "Russian twist", "Woodchopper", "Bicycle crunch", "Superman", "Bird dog");

            Add(d, "Full body and cardio", "Full body", "Burpees", "Kettlebell swing", "Clean and press", "Thrusters", "Battle ropes", "Box jumps", "Farmer's carry");
            Add(d, "Full body and cardio", "Cardio", "Treadmill run", "Stationary bike", "Rowing machine", "Elliptical", "Jump rope", "Stair climber", "Swimming");

            return d;
        }

        private static void Add(Dictionary<string, List<KeyValuePair<string, string[]>>> d, string area, string group, params string[] exercises)
        {
            List<KeyValuePair<string, string[]>> list;
            if (!d.TryGetValue(area, out list))
            {
                list = new List<KeyValuePair<string, string[]>>();
                d[area] = list;
            }
            list.Add(new KeyValuePair<string, string[]>(group, exercises));
        }

        /// <summary>"All" followed by the muscle groups of a body area.</summary>
        public static List<string> Groups(string area)
        {
            var result = new List<string> { All };
            List<KeyValuePair<string, string[]>> list;
            if (area != null && Data.TryGetValue(area, out list))
            {
                foreach (var pair in list) { result.Add(pair.Key); }
            }
            return result;
        }

        /// <summary>The exercises of one muscle group, or of the whole body area when the group is "All".</summary>
        public static List<string> Exercises(string area, string group)
        {
            var result = new List<string>();
            List<KeyValuePair<string, string[]>> list;
            if (area == null || !Data.TryGetValue(area, out list)) { return result; }
            foreach (var pair in list)
            {
                if (string.IsNullOrEmpty(group) || group == All || pair.Key == group)
                {
                    result.AddRange(pair.Value);
                }
            }
            return result;
        }
    }
}
