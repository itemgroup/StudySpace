using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace StudySpace
{
    [Serializable]
    public sealed class SeatRequirements
    {
        public bool quiet;
        public bool power;
        public bool accessible;
        public int groupSize = 1;
        public string requestedZone;
        public string requestedSide;
        public string[] excludedZones = Array.Empty<string>();
        public string[] requestedSeatIds = Array.Empty<string>();
        public string[] excludedSeatIds = Array.Empty<string>();
        [NonSerialized] private bool preferQuiet;
        [NonSerialized] private bool preferPower;
        [NonSerialized] private bool preferAccessible;

        private const string Quiet = @"\b(?:quiet(?:ness)?|calm|silent|low.noise)\b|安静|安靜|宁静|寧靜";
        private const string Power = @"\b(?:power|electricity|outlets?|sockets?|charg(?:e|er|ing)|plugs?(?:ged)?\s+in)\b|电源|電源|插座|充电|充電";
        private const string Accessible = @"\b(?:accessible|accessibility|wheelchairs?|step.free)\b|无障碍|無障礙|轮椅|輪椅";
        private const string Preference = @"\b(?:prefer(?:red|ably)?|ideally|optional(?:ly)?|nice to have|if (?:possible|available)|bonus|would be helpful|would be nice|does not matter|doesn't matter|don'?t\s+(?:need|mind|care)|do not\s+(?:need|mind|care)|no need|not(?!\s+only))\b|最好|尽量|盡量|优先|優先|不(?:必|需要|用|介意|要求)|不是必须|不是必須|可选|可選|有就好";
        private const string Mandatory = @"\b(?:must|essential|required|necessary|non.negotiable|mandatory|need(?:s)?|require(?:s|d)?|only)\b|必须|必須|一定|务必|務必|不能没有|不能沒有";
        private const string SplitTerms = @"[.!?;,。！？；，]|\b(?:but|however|although|whereas)\b|但是|不过|不過|但";
        private const string NoiseAccepted = @"\b(?:don'?t|do not)\s+mind\b[^.!?;,]*\bnoise\b|\bnoise (?:is fine|is ok(?:ay)?|does not matter|doesn't matter)\b|不介意(?:有)?噪[音声聲]";
        private const string PositivePreference = @"\b(?:prefer(?:red|ably)?|ideally|nice to have|if (?:possible|available)|bonus|would be (?:helpful|nice))\b|最好|尽量|盡量|优先|優先|有就好";
        private const string NoPreference = @"\b(?:does not matter|doesn't matter|don'?t\s+(?:need|mind|care|want)|do not\s+(?:need|mind|care|want)|no need|prefer not)\b|不(?:必|需要|用|介意|要求)";

        public static SeatRequirements FromRequest(string text, SeatRequirements previous = null)
        {
            var requirements = previous?.Copy() ?? new SeatRequirements();
            string input = (text ?? string.Empty).Replace('’', '\'');
            // In "from a quiet seat to the discussion area", the source describes
            // the old location, not requirements for the new destination.
            input = Regex.Replace(input, @"(?:从|從)[^.!?;。！？；]*?(?:换到|換到|换去|換去|改到|搬到|移到)", "换到");
            input = Regex.Replace(input, @"\bfrom\b[^.!?;]*?\bto\b", "to", RegexOptions.IgnoreCase);
            bool explicitSeats = ReadSeatSelection(input, requirements);
            ReadZoneSelection(input, requirements, explicitSeats);
            ReadSideSelection(input, requirements);
            // Complaints about the current seat also express a requirement for the next one.
            input = Regex.Replace(input, @"这里太吵|這裡太吵|太吵了?|太嘈杂|太嘈雜|\btoo\s+(?:noisy|loud)\b", " quiet ", RegexOptions.IgnoreCase);
            requirements.groupSize = previous?.groupSize ?? 1;
            const string number = @"[1-9]\d*|[一二两兩三四五六七八九十百千]+|one|two|three|four|five|six|seven|eight|nine|ten";
            Match group = Regex.Match(input, @"(?:\b(?:group|party)\s+of\s+(?<number>" + number + @")\b)|(?<number>" + number + @")\s*(?:people\b|persons\b|seats\b|[个個]?人|[个個]座位)", RegexOptions.IgnoreCase);
            if (group.Success) requirements.groupSize = ParseGroupSize(group.Groups["number"].Value);
            else if (Regex.IsMatch(input, @"\b(?:just me|alone)\b", RegexOptions.IgnoreCase)) requirements.groupSize = 1;
            input = Regex.Replace(input, "(?<!而)且", "而且");
            input = Regex.Replace(input, @"[,，]\s*(?=if (?:possible|available)\b|有就好)", " ", RegexOptions.IgnoreCase);
            foreach (string statement in Regex.Split(input, SplitTerms, RegexOptions.IgnoreCase))
            {
                if (Matches(statement, NoiseAccepted))
                    requirements.quiet = requirements.preferQuiet = false;
                string clause = statement.Trim();
                if (clause.Length == 0) continue;
                // Treat compound requests with independent modifiers as separate clauses.
                foreach (string part in Regex.Split(clause, @"\band\b(?=[^.!?;,]*(?:" + Mandatory + "|" + Preference + @"))|(?:而且|以及)(?=[^。；，]*(?:" + Mandatory + "|" + Preference + @"))", RegexOptions.IgnoreCase))
                {
                    UpdateAttribute(part, Quiet, ref requirements.quiet, ref requirements.preferQuiet);
                    UpdateAttribute(part, Power, ref requirements.power, ref requirements.preferPower);
                    UpdateAttribute(part, Accessible, ref requirements.accessible, ref requirements.preferAccessible);
                }
            }
            return requirements;
        }

        public SeatRequirements Copy()
        {
            var copy = (SeatRequirements)MemberwiseClone();
            copy.requestedSeatIds = requestedSeatIds?.ToArray() ?? Array.Empty<string>();
            copy.excludedSeatIds = excludedSeatIds?.ToArray() ?? Array.Empty<string>();
            copy.excludedZones = excludedZones?.ToArray() ?? Array.Empty<string>();
            return copy;
        }

        private static int ParseGroupSize(string value)
        {
            if (int.TryParse(value, out int count)) return count;
            string[] words = { "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten" };
            int index = Array.FindIndex(words, word => word.Equals(value, StringComparison.OrdinalIgnoreCase));
            if (index >= 0) return index + 1;
            value = value.Replace('两', '二').Replace('兩', '二');
            if (value.Contains("百") || value.Contains("千")) return 100; // Clearly beyond this demo's capacity.
            string digits = "〇一二三四五六七八九";
            int ten = value.IndexOf('十');
            if (ten >= 0)
                return (ten == 0 ? 1 : digits.IndexOf(value[0])) * 10 +
                    (ten == value.Length - 1 ? 0 : digits.IndexOf(value[ten + 1]));
            return value.Length == 1 && digits.IndexOf(value[0]) > 0 ? digits.IndexOf(value[0]) : 99;
        }

        public static bool AsksForAnotherSeat(string text) => Matches(text ?? "",
            @"换.*(?:座|位置)|換.*(?:座|位置)|(?:其他|其它|别的|別的|另一个|另一個).*(?:座|位置)|\b(?:another|different|elsewhere|change\s+(?:my\s+)?seats?)\b");

        private static bool ReadSeatSelection(string input, SeatRequirements requirements)
        {
            var requested = new List<string>(requirements.requestedSeatIds);
            var excluded = new HashSet<string>(requirements.excludedSeatIds);
            if (AsksForAnotherSeat(input)) requested.Clear();
            bool newSelection = false;
            foreach (string clause in Regex.Split(input, @"[,，。.!?！？;；]"))
            {
                int end = 0;
                bool negative = false;
                foreach (Match seat in Regex.Matches(clause, @"(?<![a-zA-Z0-9])S\s*0*(\d{1,3})(?!\d)", RegexOptions.IgnoreCase))
                {
                    string prefix = clause.Substring(end, seat.Index - end);
                    // A seat mentioned as the current location is context, not a destination.
                    if (Matches(prefix, @"(?:(?:现在|現在|目前|当前|當前)(?:正)?(?:坐在?|在|座位(?:是|为|為)?)|(?:我|我们|我們)(?:正)?坐在|\b(?:currently\s+(?:sitting\s+)?(?:at|in)|(?:I am|I'm|we are|we're)\s+(?:sitting\s+)?(?:at|in)))\s*$") ||
                        Matches(clause.Substring(seat.Index + seat.Length), @"^\s*(?:是我(?:现在|目前)?的座位|is\s+(?:my\s+)?current\s+seat)"))
                    {
                        end = seat.Index + seat.Length;
                        negative = false;
                        continue;
                    }
                    bool connected = Matches(prefix, @"^\s*(?:(?:和|或|以及|、|and|or|/|&)\s*)*$");
                    negative = Matches(prefix,
                        @"(?:不要|不想|不坐|不选|不選|别|別|避开|避開|排除|\b(?:not|avoid|except|don'?t|do not)\b)\s*(?:再|给我|給我|推荐|推薦|坐在?|选择|選擇|seat|sit|at|recommend|\s)*$") ||
                        (connected && negative);
                    string id = "S" + int.Parse(seat.Groups[1].Value);
                    if (negative)
                    {
                        excluded.Add(id);
                        requested.Remove(id);
                    }
                    else
                    {
                        if (!newSelection) { requested.Clear(); requirements.requestedZone = null; requirements.requestedSide = null; newSelection = true; }
                        if (!requested.Contains(id)) requested.Add(id);
                        excluded.Remove(id);
                    }
                    end = seat.Index + seat.Length;
                }
            }
            requirements.requestedSeatIds = requested.ToArray();
            requirements.excludedSeatIds = excluded.OrderBy(id => id).ToArray();
            return newSelection;
        }

        private static void ReadZoneSelection(string input, SeatRequirements requirements, bool explicitSeats)
        {
            const string zones = @"(?<discussion>讨论区(?:域)?|討論區(?:域)?|\bdiscussion\s+(?:area|zone)\b)|(?<silent>安静区|安靜區|静音区|靜音區|自习区|自習區|\b(?:quiet|silent)\s+(?:area|zone)\b)|(?<accessible>无障碍区|無障礙區|\baccessible\s+(?:area|zone)\b)";
            var excluded = new HashSet<string>(requirements.excludedZones ?? Array.Empty<string>());
            foreach (Match zone in Regex.Matches(input, zones, RegexOptions.IgnoreCase))
            {
                string prefix = input.Substring(0, zone.Index);
                string name = zone.Groups["discussion"].Success ? "Discussion" : zone.Groups["silent"].Success ? "Silent" : "Accessible";
                if (Matches(prefix, @"(?:不要|不想|别|別|避开|避開|\b(?:not|avoid|don'?t|do not)\b)\s*(?:去|坐在?|换到|換到|move|to|the|\s)*$"))
                {
                    excluded.Add(name);
                    if (requirements.requestedZone == name) requirements.requestedZone = null;
                    if (!explicitSeats) requirements.requestedSeatIds = Array.Empty<string>();
                    continue;
                }
                requirements.requestedZone = name;
                requirements.requestedSide = null;
                excluded.Remove(name);
                if (!explicitSeats) requirements.requestedSeatIds = Array.Empty<string>();
                if (requirements.requestedZone == "Discussion")
                    requirements.quiet = requirements.preferQuiet = false;
                else if (requirements.requestedZone == "Silent")
                {
                    requirements.quiet = true;
                    requirements.preferQuiet = false;
                }
                else requirements.accessible = true;
            }
            requirements.excludedZones = excluded.OrderBy(zone => zone).ToArray();
        }

        private static void ReadSideSelection(string input, SeatRequirements requirements)
        {
            foreach (Match side in Regex.Matches(input, @"(?<right>右[侧側边邊]|\bright(?:-hand)?\s+(?:side|half)\b)|(?<left>左[侧側边邊]|\bleft(?:-hand)?\s+(?:side|half)\b)", RegexOptions.IgnoreCase))
            {
                string name = side.Groups["right"].Success ? "Right" : "Left";
                bool negative = Matches(input.Substring(0, side.Index), @"(?:不要|不想|别|別|避开|避開|\b(?:not|avoid|don'?t|do not)\b)\s*(?:去|坐在?|换到|換到|move|to|the|\s)*$");
                requirements.requestedSide = negative ? name == "Right" ? "Left" : "Right" : name;
            }
        }

        public bool MatchesLocation(SeatState seat)
        {
            if (!string.IsNullOrEmpty(requestedZone) && seat.zone != requestedZone) return false;
            if ((excludedZones ?? Array.Empty<string>()).Contains(seat.zone)) return false;
            if (string.IsNullOrEmpty(requestedSide)) return true;
            SeatLocation location = LibraryLayout.Seats.FirstOrDefault(item => item.Id == seat.seatId);
            return location != null && (requestedSide == "Right" ? location.Position.x > 0 : location.Position.x < 0);
        }

        private static void UpdateAttribute(string clause, string term, ref bool required, ref bool preferred)
        {
            if (!Matches(clause, term)) return;
            required = Resolve(clause, term, required);
            preferred = !required && Matches(clause, PositivePreference) && !Matches(clause, NoPreference);
        }

        public string[] Preferred
        {
            get
            {
                var values = new List<string>(3);
                if (preferQuiet) values.Add("quiet");
                if (preferPower) values.Add("power");
                if (preferAccessible) values.Add("accessibility");
                return values.ToArray();
            }
        }

        private static bool Resolve(string clause, string term, bool inherited)
        {
            Match attribute = Regex.Match(clause, term, RegexOptions.IgnoreCase);
            if (!attribute.Success) return inherited;
            Match comparison = Regex.Match(clause, @"\b(?:less important than|more (?:important|essential) than|matters more than|over)\b", RegexOptions.IgnoreCase);
            if (comparison.Success)
            {
                // A comparison relaxes the lower-priority attribute. It does not invent a new hard requirement.
                bool lowerPriority = comparison.Value.StartsWith("less", StringComparison.OrdinalIgnoreCase)
                    ? attribute.Index < comparison.Index : attribute.Index > comparison.Index;
                return !lowerPriority && inherited;
            }
            // Equivalent attribute names are not alternatives between different requirements.
            clause = Regex.Replace(clause, "(?:" + term + @")\s+or\s+(?:" + term + ")", attribute.Value, RegexOptions.IgnoreCase);
            clause = Regex.Replace(clause,
                @"\b(?:cannot|can't|can not)\s+(?:work|study|do|manage)\s+without\s+(?=(?:" + term + "))",
                "need ", RegexOptions.IgnoreCase);
            // Negation or optional wording applies to this clause, including "I need ..., if possible".
            return !Matches(clause, Preference) && !Matches(clause, @"\b(?:without|no|or)\b|不要|或者");
        }

        private static bool Matches(string text, string pattern) => Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase);

        public string[] MissingFrom(SeatState seat)
        {
            var missing = new List<string>(3);
            if (quiet && (!seat.quiet || seat.noiseLevel >= 2)) missing.Add("quiet");
            if (power && !seat.power) missing.Add("power");
            if (accessible && !seat.accessible) missing.Add("accessibility");
            if (!string.IsNullOrEmpty(requestedZone) && seat.zone != requestedZone) missing.Add("zone " + requestedZone);
            if ((excludedZones ?? Array.Empty<string>()).Contains(seat.zone)) missing.Add("excluded zone " + seat.zone);
            if (!string.IsNullOrEmpty(requestedSide))
            {
                SeatLocation location = LibraryLayout.Seats.FirstOrDefault(item => item.Id == seat.seatId);
                if (location == null || (requestedSide == "Right" ? location.Position.x <= 0 : location.Position.x >= 0)) missing.Add("side " + requestedSide);
            }
            return missing.ToArray();
        }

        public override string ToString()
        {
            var attributes = new List<string>();
            if (quiet) attributes.Add("quiet");
            if (power) attributes.Add("power");
            if (accessible) attributes.Add("accessibility");
            string[] items = attributes.ToArray();
            return (items.Length == 0 ? "none recognized" : string.Join(", ", items)) + (groupSize > 1 ? " / group of " + groupSize : "") +
                (requestedSeatIds.Length == 0 ? "" : " / requested: " + string.Join(", ", requestedSeatIds)) +
                (string.IsNullOrEmpty(requestedZone) ? "" : " / zone: " + requestedZone) +
                (string.IsNullOrEmpty(requestedSide) ? "" : " / side: " + requestedSide) +
                (excludedZones.Length == 0 ? "" : " / exclude zones: " + string.Join(", ", excludedZones)) +
                (excludedSeatIds.Length == 0 ? "" : " / exclude: " + string.Join(", ", excludedSeatIds));
        }
    }
}
