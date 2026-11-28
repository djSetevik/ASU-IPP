using System;
using System.Text.RegularExpressions;

namespace ASUIPP.Core.Models
{
    public class AcademicPeriod
    {
        public int PeriodId { get; set; }
        public int YearStart { get; set; } // 2024 для "2024-2025"
        public int Semester { get; set; }  // 1 или 2

        public string AcademicYear => $"{YearStart}-{YearStart + 1}";
        public string DisplayName => YearStart == 0 ? "Без семестра" : $"{AcademicYear}, {Semester} семестр";

        public static AcademicPeriod Parse(string year, string semester)
        {
            var match = Regex.Match(year ?? "", @"^\s*([0-9]{4})(?:\s*[-–—/]\s*([0-9]{4}))?\s*$");
            if (!match.Success || !int.TryParse(semester, out var number) || (number != 1 && number != 2))
                return null;

            int start = int.Parse(match.Groups[1].Value);
            if (start < 1900 || start > 9998 ||
                (match.Groups[2].Success && int.Parse(match.Groups[2].Value) != start + 1))
                return null;

            return new AcademicPeriod { YearStart = start, Semester = number };
        }

        public static AcademicPeriod Current(DateTime today) => new AcademicPeriod
        {
            YearStart = today.Month >= 9 ? today.Year : today.Year - 1,
            Semester = today.Month >= 2 && today.Month <= 8 ? 2 : 1
        };
    }
}
