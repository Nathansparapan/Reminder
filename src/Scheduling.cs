using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Reminder
{
    internal static class Scheduling
    {
        private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        private const string HoursInWords = "uma?|dois|duas|tr[eê]s|quatro|cinco|seis|sete|oito|nove|dez|onze|doze|treze|quatorze|catorze|quinze|dezesseis|dezessete|dezoito|dezenove|vinte(?: e (?:um|dois|tr[eê]s))?";
        private const string Day = @"(?:(?:para\s+)?(?<day>depois de amanh[ãa]|amanh[ãa]|hoje|(?:dia\s+)?\d{1,2}/\d{1,2}(?:/\d{4})?)[\s,]+)?";
        private const string Clock = @"[àa]s\s+(?:(?<compact>[0-9]{4})|(?<hour>\d{1,2}|" +
            HoursInWords + @")(?:(?:\s*[:h]\s*)(?<minute>\d{1,2})|h|\s+horas?)?(?:\s+e\s+(?<spoken>\d{1,2}|meia|quinze|trinta|quarenta e cinco|cinquenta)(?:\s+minutos?)?)?(?:\s+d[ae]\s+(?<period>manh[ãa]|tarde|noite))?)";
        private static readonly Regex PrioritySuffix = new Regex(
            @"[\s,.]+(?:(?:defin(?:a|ir)|marqu(?:e|ar))\s+(?:(?:ess[ae]|est[ae]|o|a)\s+)?(?:lembrete|tarefa)\s+como\s+(?:a\s+)?|com\s+)?prioridade\s+(alta|normal|baixa)[.!?]*$", Options);
        private static readonly Regex Relative = new Regex(
            @"^(?<title>.+?)[\s,]+(?:daqui a|em)\s+(?<amount>\d{1,4}|uma?|dois|duas|tr[eê]s|quatro|cinco|seis|sete|oito|nove|dez|quinze|vinte|trinta)\s+(?<unit>minutos?|horas?|dias?)$", Options);
        private static readonly Regex Calendar = new Regex(
            @"^(?<title>.+?)[\s,]+" + Day + Clock + "$", Options);
        private static readonly Regex PrefixCalendar = new Regex(
            @"^(?:(?:preciso que|pode)\s+)?(?:voc[eê]\s+)?(?:me lembre|me lembrar|lembrar-me|lembre-me)[\s,]+" +
            Day + Clock + @"[\s,]+(?:de|para)\s+(?<title>.+)$", Options);
        private static readonly Regex OtherClock = new Regex(@"\b" + Clock + @"(?=$|[\s,.!?])", Options);
        private static readonly Regex OtherDay = new Regex(@"\b(?:hoje|amanh[ãa]|\d{1,2}/\d{1,2}(?:/\d{4})?)\b", Options);
        private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");
        private static readonly Regex CompactInput = new Regex(@"\A[0-9]{4}\z");

        public static bool TryRead(string input, DateTime now, out string title, out DateTime when, out Priority? priority)
        {
            title = null;
            when = default(DateTime);
            priority = null;
            string phrase = input.Trim().TrimEnd('.', '!', '?');
            var suffix = PrioritySuffix.Match(phrase);
            if (suffix.Success)
            {
                string value = suffix.Groups[1].Value.ToLowerInvariant();
                priority = value == "alta" ? Priority.High : value == "baixa" ? Priority.Low : Priority.Normal;
                phrase = phrase.Substring(0, suffix.Index).TrimEnd(',', '.', ' ');
            }

            var relative = Relative.Match(phrase);
            if (relative.Success)
            {
                int amount = ReadNumber(relative.Groups["amount"].Value);
                string unit = relative.Groups["unit"].Value;
                if (amount <= 0) return false;
                double minutes = amount * (unit.StartsWith("d", StringComparison.OrdinalIgnoreCase) ? 1440 :
                    unit.StartsWith("h", StringComparison.OrdinalIgnoreCase) ? 60 : 1);
                when = new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerMinute).AddMinutes(minutes);
                title = CleanTitle(relative.Groups["title"].Value);
                return title.Length > 0 && !OtherClock.IsMatch(title);
            }

            var calendar = PrefixCalendar.Match(phrase);
            if (!calendar.Success) calendar = Calendar.Match(phrase);
            if (!calendar.Success) return false;
            int hour = ReadNumber(calendar.Groups["hour"].Value);
            string minuteText = calendar.Groups["minute"].Value;
            string spoken = calendar.Groups["spoken"].Value;
            if (minuteText.Length > 0 && spoken.Length > 0) return false;
            int minute = minuteText.Length > 0 ? ReadNumber(minuteText) :
                spoken.Length == 0 ? 0 : ReadNumber(spoken);
            string compact = calendar.Groups["compact"].Value;
            if (compact.Length == 4)
            {
                hour = ReadNumber(compact.Substring(0, 2));
                minute = ReadNumber(compact.Substring(2));
            }
            string period = calendar.Groups["period"].Value.ToLowerInvariant();
            if (hour < 0 || hour > 23 || minute < 0 || minute > 59 || (period.Length > 0 && (hour < 1 || hour > 12))) return false;
            if (period == "tarde" || period == "noite") hour = hour % 12 + 12;
            if (period.StartsWith("manh") && hour == 12) hour = 0;

            string day = calendar.Groups["day"].Value.ToLowerInvariant();
            DateTime date = now.Date;
            if (day.StartsWith("depois")) date = date.AddDays(2);
            else if (day.StartsWith("amanh")) date = date.AddDays(1);
            else if (day.Contains("/"))
            {
                string numeric = day.Replace("dia ", "");
                if (numeric.Split('/').Length == 2) numeric += "/" + now.Year;
                if (!DateTime.TryParseExact(numeric, "d/M/yyyy", Culture, DateTimeStyles.None, out date)) return false;
            }

            when = date.AddHours(hour).AddMinutes(minute);
            title = CleanTitle(calendar.Groups["title"].Value);
            return title.Length > 0 && !OtherClock.IsMatch(title) &&
                (day.Length > 0 || !OtherDay.IsMatch(title));
        }

        public static bool TryReadDateInput(string input, int referenceYear, out DateTime date)
        {
            string numeric = Regex.Replace(input.Trim(), @"\s*/\s*|\s+", "/");
            if (CompactInput.IsMatch(numeric)) numeric = numeric.Insert(2, "/");
            if (numeric.IndexOf('/') == numeric.LastIndexOf('/'))
                numeric += "/" + referenceYear.ToString("D4", Culture);
            return DateTime.TryParseExact(numeric, "d/M/yyyy", Culture, DateTimeStyles.None, out date);
        }

        public static bool TryReadClockInput(string input, out TimeSpan time)
        {
            string clock = input.Trim();
            if (CompactInput.IsMatch(clock)) clock = clock.Insert(2, ":");
            else if (!clock.Contains(':')) clock += ":00";
            bool valid = DateTime.TryParseExact(clock, new[] { "H:mm", "HH:mm" }, Culture,
                DateTimeStyles.NoCurrentDateDefault, out var parsed);
            time = parsed.TimeOfDay;
            return valid;
        }

        public static bool TryGetFutureTime(DateTime date, string clock, DateTime now, out DateTime when)
        {
            when = default(DateTime);
            if (!TryReadClockInput(clock, out var time)) return false;
            when = date.Date + time;
            return when > now && !TimeZoneInfo.Local.IsInvalidTime(when) && !TimeZoneInfo.Local.IsAmbiguousTime(when);
        }

        private static string CleanTitle(string title)
        {
            return Regex.Replace(title.Trim(' ', ','), @"^(?:me lembre de|lembrar de)\s+", "", Options).Trim();
        }

        private static int ReadNumber(string text)
        {
            int number;
            if (int.TryParse(text, out number)) return number;
            switch (text.ToLowerInvariant())
            {
                case "um": case "uma": return 1;
                case "dois": case "duas": return 2;
                case "três": case "tres": return 3;
                case "quatro": return 4;
                case "cinco": return 5;
                case "seis": return 6;
                case "sete": return 7;
                case "oito": return 8;
                case "nove": return 9;
                case "dez": return 10;
                case "onze": return 11;
                case "doze": return 12;
                case "treze": return 13;
                case "quatorze": case "catorze": return 14;
                case "quinze": return 15;
                case "dezesseis": return 16;
                case "dezessete": return 17;
                case "dezoito": return 18;
                case "dezenove": return 19;
                case "vinte": return 20;
                case "vinte e um": return 21;
                case "vinte e dois": return 22;
                case "vinte e tres": case "vinte e três": return 23;
                case "meia": case "trinta": return 30;
                case "quarenta e cinco": return 45;
                case "cinquenta": return 50;
                default: return -1;
            }
        }
    }
}
