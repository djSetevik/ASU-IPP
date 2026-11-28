using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ASUIPP.Core.Data;
using ASUIPP.Core.Data.Repositories;
using ASUIPP.Core.Helpers;
using ASUIPP.Core.Models;
using OfficeOpenXml;
using OfficeOpenXml.Style;
using NPOI.HSSF.UserModel;
using NPOI.SS.UserModel;

namespace ASUIPP.Core.Services
{
    public class ReportService
    {
        private readonly ReferenceRepository _refRepo;
        private readonly WorkRepository _workRepo;
        private readonly TeacherRepository _teacherRepo;
        private readonly SettingsRepository _settingsRepo;

        public ReportService(DatabaseContext dbContext)
        {
            _refRepo = new ReferenceRepository(dbContext);
            _workRepo = new WorkRepository(dbContext);
            _teacherRepo = new TeacherRepository(dbContext);
            _settingsRepo = new SettingsRepository(dbContext);
        }

        public string GenerateSummaryReport(string outputDirectory)
        {
            var settings = _settingsRepo.GetAppSettings();
            string department = FileHelper.SanitizeFileName(settings.DepartmentShortName);
            string filePath = Path.Combine(outputDirectory, $"Сводный_отчёт_{department}_{DateTime.Now:yyyy-MM-dd}.xls");
            return GenerateSummaryReport(filePath, settings.ReferenceFilePath);
        }

        public string GenerateSummaryReport(string outputFilePath, string templatePath)
        {
            var period = _settingsRepo.GetActivePeriod();
            if (period.PeriodId == 0)
                throw new InvalidOperationException("Для сводного отчёта выберите учебный семестр.");
            if (!File.Exists(templatePath))
                throw new FileNotFoundException("Выберите исходную таблицу показателей в формате XLS.", templatePath);
            if (!string.Equals(Path.GetExtension(outputFilePath), ".xls", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Сводный отчёт должен иметь расширение .xls.");
            if (string.Equals(Path.GetFullPath(templatePath), Path.GetFullPath(outputFilePath), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Сохраните отчёт под другим именем, чтобы сохранить исходную таблицу.");

            using (var source = new FileStream(templatePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var workbook = new HSSFWorkbook(source))
            {
                var sheets = ExcelImportService.GetFormSheets(workbook).ToList();
                var first = sheets[0];
                var itemRows = ExcelImportService.ReadReference(first, new List<Section>(), new List<WorkItem>());
                if (itemRows.Count == 0)
                    throw new InvalidDataException("В выбранном шаблоне отсутствуют строки показателей.");

                var templateNames = sheets.SelectMany(sheet => sheet.GetRow(4)?.Cells ?? Enumerable.Empty<ICell>())
                    .Where(cell => cell.ColumnIndex >= ExcelImportService.FirstTeacherColumn && cell.CellType == CellType.String)
                    .Select(cell => cell.StringCellValue.Trim()).ToList();
                var teachers = _teacherRepo.GetAll().OrderBy(teacher =>
                {
                    int index = templateNames.IndexOf(teacher.ShortName);
                    return index < 0 ? int.MaxValue : index;
                }).ToList();

                int offset = 0;
                ISheet continuation = sheets.Last();
                foreach (var sheet in sheets)
                    offset += FillTeacherColumns(sheet, itemRows, teachers, offset, period.PeriodId);

                while (offset < teachers.Count)
                {
                    int number = workbook.NumberOfSheets;
                    var sheet = workbook.CloneSheet(workbook.GetSheetIndex(continuation));
                    workbook.SetSheetName(number, $"Продолжение {number}");
                    offset += FillTeacherColumns(sheet, itemRows, teachers, offset, period.PeriodId);
                }

                var header = first.GetRow(0) ?? first.CreateRow(0);
                (header.GetCell(4) ?? header.CreateCell(4)).SetCellValue(period.Semester);
                (header.GetCell(8) ?? header.CreateCell(8)).SetCellValue(period.AcademicYear);
                HSSFFormulaEvaluator.EvaluateAllFormulaCells(workbook);

                using (var output = File.Create(outputFilePath))
                    workbook.Write(output);
            }

            return outputFilePath;
        }

        private int FillTeacherColumns(ISheet sheet, List<ExcelImportService.ItemRowData> itemRows,
            List<Teacher> teachers, int offset, int periodId)
        {
            const int firstColumn = ExcelImportService.FirstTeacherColumn;
            var nameRow = sheet.GetRow(4) ?? throw new InvalidDataException("В шаблоне отсутствует строка с ФИО преподавателей.");
            var teacherGrid = sheet.MergedRegions.FirstOrDefault(region =>
                region.FirstRow == 3 && region.LastRow == 3 && region.FirstColumn == firstColumn);
            int lastColumn = teacherGrid?.LastColumn ?? (nameRow.LastCellNum - 1);
            if (lastColumn < firstColumn)
                throw new InvalidDataException("В шаблоне отсутствуют столбцы для преподавателей.");

            var scoreRows = itemRows.ToDictionary(item => item.RowIndex);
            int count = Math.Max(0, Math.Min(lastColumn - firstColumn + 1, teachers.Count - offset));
            for (int column = firstColumn; column <= lastColumn; column++)
            {
                int index = column - firstColumn;
                var nameCell = nameRow.GetCell(column) ?? nameRow.CreateCell(column);
                nameCell.SetCellType(CellType.Blank);
                var scores = Enumerable.Empty<PlannedWork>();
                if (index < count)
                {
                    var teacher = teachers[offset + index];
                    nameCell.SetCellValue(teacher.ShortName);
                    scores = _workRepo.GetByTeacherAndPeriod(teacher.TeacherId, periodId, includeFiles: false);
                }

                var pointsByItem = scores.ToLookup(work => (work.SectionId, work.ItemId));
                for (int rowIndex = nameRow.RowNum + 1; rowIndex <= sheet.LastRowNum; rowIndex++)
                {
                    var row = sheet.GetRow(rowIndex);
                    if (row == null) continue;

                    var cell = row.GetCell(column);
                    if (scoreRows.TryGetValue(rowIndex, out var item))
                    {
                        int points = pointsByItem[(item.SectionId, item.ItemId)].Sum(work => work.Points);
                        if (cell?.CellType == CellType.Formula || points == 0)
                            cell?.SetCellType(CellType.Blank);
                        if (points != 0)
                            (cell ?? row.CreateCell(column)).SetCellValue(points);
                    }
                    else if (cell != null && cell.CellType != CellType.Formula && cell.CellType != CellType.Blank)
                    {
                        cell.SetCellType(CellType.Blank);
                    }
                }
            }

            return count;
        }

        public string GeneratePersonalReport(string teacherId, string outputPath)
        {
            var teacher = _teacherRepo.GetById(teacherId);
            if (teacher == null) throw new InvalidOperationException("Преподаватель не найден.");

            var sections = _refRepo.GetAllSections();
            var period = _settingsRepo.GetActivePeriod();
            var works = _workRepo.GetByTeacherAndPeriod(teacherId, period.PeriodId);
            var settings = _settingsRepo.GetAppSettings();

            using (var package = new ExcelPackage())
            {
                var ws = package.Workbook.Worksheets.Add("Индивидуальный отчёт");

                ws.Cells[1, 1].Value = $"Индивидуальный отчёт: {teacher.FullName}";
                ws.Cells[1, 1].Style.Font.Bold = true;
                ws.Cells[1, 1].Style.Font.Size = 14;
                ws.Cells[2, 1].Value = $"Кафедра: {settings.DepartmentName}";
                ws.Cells[3, 1].Value = period.DisplayName;

                int headerRow = 5;
                string[] headers = { "Раздел", "Пункт", "Название работы", "Баллы", "Статус", "Дата", "Файлы" };
                for (int c = 0; c < headers.Length; c++)
                {
                    ws.Cells[headerRow, c + 1].Value = headers[c];
                    ws.Cells[headerRow, c + 1].Style.Font.Bold = true;
                }

                var headerRange = ws.Cells[headerRow, 1, headerRow, headers.Length];
                headerRange.Style.Fill.PatternType = ExcelFillStyle.Solid;
                headerRange.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.FromArgb(220, 230, 241));
                headerRange.Style.Border.Bottom.Style = ExcelBorderStyle.Thin;

                int row = headerRow + 1;
                int grandTotal = 0;

                foreach (var section in sections)
                {
                    var sectionWorks = works.Where(w => w.SectionId == section.SectionId)
                        .OrderBy(w => w.ItemId).ToList();

                    if (!sectionWorks.Any()) continue;

                    ws.Cells[row, 1].Value = $"{section.SectionId}. {section.Name}";
                    ws.Cells[row, 1].Style.Font.Bold = true;
                    ws.Cells[row, 1, row, headers.Length].Merge = true;
                    ws.Cells[row, 1, row, headers.Length].Style.Fill.PatternType = ExcelFillStyle.Solid;
                    ws.Cells[row, 1, row, headers.Length].Style.Fill.BackgroundColor.SetColor(
                        System.Drawing.Color.FromArgb(240, 240, 240));

                    var rawSectionTotal = sectionWorks.Sum(w => w.Points);
                    var sectionTotal = Math.Min(rawSectionTotal, PointsLimits.MaxPerSection);
                    grandTotal += sectionTotal;

                    // Показываем с пометкой если превышен лимит
                    ws.Cells[row, headers.Length].Value = rawSectionTotal > PointsLimits.MaxPerSection
                        ? $"{sectionTotal} (из {rawSectionTotal})"
                        : sectionTotal.ToString();
                    row++;

                    foreach (var work in sectionWorks)
                    {
                        var workItem = _refRepo.GetWorkItem(work.SectionId, work.ItemId);

                        ws.Cells[row, 1].Value = $"{section.SectionId}. {section.Name}";
                        ws.Cells[row, 2].Value = workItem?.DisplayId ?? work.ItemId;
                        ws.Cells[row, 3].Value = work.WorkName;
                        ws.Cells[row, 4].Value = work.Points;
                        ws.Cells[row, 5].Value = StatusToString(work.Status);
                        ws.Cells[row, 6].Value = work.DueDate?.ToString("dd.MM.yyyy") ?? "";
                        ws.Cells[row, 7].Value = string.Join(", ",
                            work.AttachedFiles.Select(f => f.FileName));
                        row++;
                    }
                }

                // Итого с лимитом
                grandTotal = Math.Min(grandTotal, PointsLimits.MaxTotal);
                ws.Cells[row, 3].Value = "ИТОГО";
                ws.Cells[row, 3].Style.Font.Bold = true;
                ws.Cells[row, 4].Value = grandTotal;
                ws.Cells[row, 4].Style.Font.Bold = true;
                ws.Cells[row, 4].Style.Font.Size = 12;
                ws.Cells[row, 1, row, headers.Length].Style.Border.Top.Style = ExcelBorderStyle.Double;

                ws.Column(1).Width = 12;
                ws.Column(2).Width = 8;
                ws.Column(3).Width = 50;
                ws.Column(4).Width = 8;
                ws.Column(5).Width = 18;
                ws.Column(6).Width = 12;
                ws.Column(7).Width = 25;

                ws.Cells[headerRow, 1, row, headers.Length].Style.WrapText = true;
                ws.Cells[headerRow, 1, row, headers.Length].Style.VerticalAlignment = ExcelVerticalAlignment.Top;

                var safeName = Helpers.FileHelper.SanitizeFileName(teacher.ShortName.Replace(".", ""));
                var filePath = Path.Combine(outputPath,
                    $"Отчёт_{safeName}_{DateTime.Now:yyyy-MM-dd}.xlsx");
                package.SaveAs(new FileInfo(filePath));
                return filePath;
            }
        }

        private string StatusToString(WorkStatus status)
        {
            switch (status)
            {
                case WorkStatus.Planned: return "Запланирована";
                case WorkStatus.InProgress: return "Выполняется";
                case WorkStatus.Done: return "Ожидает подтверждения";
                case WorkStatus.Confirmed: return "Подтверждена";
                default: return status.ToString();
            }
        }
    }
}
