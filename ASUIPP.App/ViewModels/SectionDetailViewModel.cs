using ASUIPP.App.Helpers;
using ASUIPP.Core.Data;
using ASUIPP.Core.Data.Repositories;
using ASUIPP.Core.Helpers;
using ASUIPP.Core.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace ASUIPP.App.ViewModels
{
    public class StatusOption
    {
        public WorkStatus Value { get; set; }
        public string DisplayName { get; set; }
    }

    public class SectionDetailViewModel : ViewModelBase
    {
        private readonly DatabaseContext _dbContext;
        private readonly string _teacherId;
        private readonly int _sectionId;
        private readonly int _periodId;
        private readonly WorkRepository _workRepo;
        private readonly ReferenceRepository _refRepo;
        // Добавьте в начало класса вместе с остальными свойствами:

        public List<StatusOption> StatusOptions { get; } = new List<StatusOption>
        {
            new StatusOption { Value = WorkStatus.Planned, DisplayName = "Запланирована" },
            new StatusOption { Value = WorkStatus.InProgress, DisplayName = "Выполняется" },
            new StatusOption { Value = WorkStatus.Done, DisplayName = "Ожидает подтверждения" },
            new StatusOption { Value = WorkStatus.Confirmed, DisplayName = "Подтверждена" }
        };

        // Публичный метод для вызова из code-behind:
        public void ChangeWorkStatus(string workId, WorkStatus newStatus)
        {
            _workRepo.UpdateStatus(workId, newStatus);
            LoadData();
        }

        private string _sectionName;
        public string SectionName
        {
            get => _sectionName;
            set => SetProperty(ref _sectionName, value);
        }

        private int _sectionPoints;
        public int SectionPoints
        {
            get => _sectionPoints;
            set => SetProperty(ref _sectionPoints, value);
        }

        private int _grandTotal;
        public int GrandTotal
        {
            get => _grandTotal;
            set => SetProperty(ref _grandTotal, value);
        }

        public ObservableCollection<PlannedWork> Works { get; }
            = new ObservableCollection<PlannedWork>();

        public RelayCommand AddWorkCommand { get; }
        public RelayCommand<PlannedWork> AttachFileCommand { get; }
        public RelayCommand<PlannedWork> DeleteWorkCommand { get; }
        public RelayCommand<PlannedWork> OpenFilesCommand { get; }
        public RelayCommand CreateReportCommand { get; }
        public RelayCommand GoBackCommand { get; }
        public RelayCommand<PlannedWork> ChangeStatusCommand { get; }

        public RelayCommand<PlannedWork> EditWorkCommand { get; }

        public event Action<PlannedWork> EditWorkRequested;

        public event Action GoBackRequested;
        public event Action AddWorkRequested;

        private readonly HashSet<string> _openedFolders = new HashSet<string>();

        public SectionDetailViewModel(DatabaseContext dbContext, string teacherId, int sectionId)
        {
            _dbContext = dbContext;
            _teacherId = teacherId;
            _sectionId = sectionId;
            _periodId = new SettingsRepository(dbContext).GetActivePeriod().PeriodId;
            _workRepo = new WorkRepository(dbContext);
            _refRepo = new ReferenceRepository(dbContext);

            AttachFileCommand = new RelayCommand<PlannedWork>(work =>
            {
                if (work == null) return;

                var dialog = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Выберите подтверждающий документ",
                    Filter = "Изображения и документы|*.jpg;*.jpeg;*.png;*.pdf|Все файлы|*.*",
                    Multiselect = true
                };

                if (dialog.ShowDialog() != true) return;

                foreach (var filePath in dialog.FileNames)
                {
                    var relativePath = FileHelper.CopyFileToStorage(filePath, _teacherId, work.WorkId);
                    var af = new AttachedFile
                    {
                        WorkId = work.WorkId,
                        FileName = System.IO.Path.GetFileName(relativePath),
                        FilePath = relativePath,
                        FileType = FileHelper.GetFileType(filePath)
                    };
                    _workRepo.InsertFile(af);
                }

                LoadData();
            });

            ChangeStatusCommand = new RelayCommand<PlannedWork>(work =>
            {
                if (work == null) return;

                // Циклически переключаем статус zaeb
                WorkStatus next;
                switch (work.Status)
                {
                    case WorkStatus.Planned: next = WorkStatus.InProgress; break;
                    case WorkStatus.InProgress: next = WorkStatus.Done; break;
                    case WorkStatus.Done: next = WorkStatus.Confirmed; break;
                    default: next = WorkStatus.Planned; break;
                }

                _workRepo.UpdateStatus(work.WorkId, next);
                LoadData();
            });

            AddWorkCommand = new RelayCommand(() => AddWorkRequested?.Invoke(), () => _periodId > 0);

            DeleteWorkCommand = new RelayCommand<PlannedWork>(work =>
            {
                if (work == null) return;
                var result = System.Windows.MessageBox.Show(
                    $"Удалить работу \"{work.WorkName}\"?",
                    "Подтверждение", System.Windows.MessageBoxButton.YesNo);
                if (result == System.Windows.MessageBoxResult.Yes)
                {
                    FileHelper.DeleteWorkFiles(_teacherId, work.WorkId);
                    _workRepo.Delete(work.WorkId);
                    LoadData();
                }
            });

            OpenFilesCommand = new RelayCommand<PlannedWork>(work =>
            {
                if (work == null) return;
                var dir = FileHelper.GetWorkFilesDir(_teacherId, work.WorkId);
                if (!System.IO.Directory.Exists(dir))
                    System.IO.Directory.CreateDirectory(dir);

                var normalizedDir = System.IO.Path.GetFullPath(dir).TrimEnd('\\');

                // Ищем уже открытое окно проводника через Shell
                try
                {
                    var shellType = Type.GetTypeFromProgID("Shell.Application");
                    dynamic shell = Activator.CreateInstance(shellType);
                    foreach (dynamic window in shell.Windows())
                    {
                        try
                        {
                            string path = new Uri(window.LocationURL).LocalPath;
                            if (string.Equals(path.TrimEnd('\\'), normalizedDir, StringComparison.OrdinalIgnoreCase))
                            {
                                // Уже открыто — активируем
                                window.Visible = true;
                                System.Runtime.InteropServices.Marshal.ReleaseComObject(window);
                                System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
                                return;
                            }
                            System.Runtime.InteropServices.Marshal.ReleaseComObject(window);
                        }
                        catch { }
                    }
                    System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
                }
                catch { }

                // Не найдено — открываем новое
                System.Diagnostics.Process.Start("explorer.exe", dir);
            });

            CreateReportCommand = new RelayCommand(() =>
            {
                System.Windows.MessageBox.Show("Генерация отчёта — в разработке", "АСУИПП");
            });

            EditWorkCommand = new RelayCommand<PlannedWork>(work =>
            {
                if (work != null)
                    EditWorkRequested?.Invoke(work);
            });

            GoBackCommand = new RelayCommand(() => GoBackRequested?.Invoke());

            LoadData();
        }
        public string ValidatePoints(int points, string excludeWorkId = null)
        {
            var allWorks = _workRepo.GetByTeacherAndPeriod(_teacherId, _periodId, includeFiles: false);
            return PointsLimits.Validate(points, _sectionId, excludeWorkId, allWorks);
        }

        public void LoadData()
        {
            var works = _workRepo.GetByTeacherSectionAndPeriod(_teacherId, _sectionId, _periodId);
            var sections = _refRepo.GetAllSections();
            var section = sections.FirstOrDefault(s => s.SectionId == _sectionId);
            SectionName = section != null ? $"{section.SectionId}. {section.Name}" : "Раздел";

            // Подгружаем WorkItem для отображения названия пункта
            foreach (var work in works)
            {
                work.WorkItem = _refRepo.GetWorkItem(work.SectionId, work.ItemId);
            }

            Works.Clear();
            foreach (var w in works)
                Works.Add(w);

            SectionPoints = System.Math.Min(
                Works.Sum(w => w.Points),
                Core.Helpers.PointsLimits.MaxPerSection);

            // Общий итого
            var allWorks = _workRepo.GetByTeacherAndPeriod(_teacherId, _periodId, includeFiles: false);
            var refRepo = new ReferenceRepository(_dbContext);
            var sectionIds = refRepo.GetAllSections().Select(s => s.SectionId).ToList();
            GrandTotal = Core.Helpers.PointsLimits.EffectiveTotal(allWorks, sectionIds);
        }

        public void AddWork(WorkItem item, string workName, int points, DateTime? dueDate)
        {
            if (_periodId == 0)
                throw new InvalidOperationException("Выберите семестр для новой работы.");
            // Убрали ValidatePoints — баллы можно ставить любые
            var work = new PlannedWork
            {
                TeacherId = _teacherId,
                PeriodId = _periodId,
                SectionId = _sectionId,
                ItemId = item.ItemId,
                WorkName = workName,
                Points = points,
                DueDate = dueDate,
                Status = WorkStatus.Planned,
            };

            _workRepo.Insert(work);
            LoadData();
        }

        public List<string> GetUsedItemIds()
        {
            return Works.Select(w => w.ItemId).ToList();
        }

        public void UpdateWork(string workId, string workName, int points,
            DateTime? dueDate, WorkStatus status, WorkItem newItem)
        {
            var work = _workRepo.GetById(workId);
            if (work == null) return;

            work.WorkName = workName;
            work.Points = points;
            work.DueDate = dueDate;
            work.Status = status;

            if (newItem != null)
            {
                work.ItemId = newItem.ItemId;
                // Не меняем SectionId — пункт в рамках текущего раздела
            }

            _workRepo.Update(work);
            LoadData();
        }
    }

    /// <summary>
    /// RelayCommand с типизированным параметром.
    /// </summary>
    public class RelayCommand<T> : System.Windows.Input.ICommand
    {
        private readonly Action<T> _execute;
        private readonly Func<T, bool> _canExecute;

        public RelayCommand(Action<T> execute, Func<T, bool> canExecute = null)
        {
            _execute = execute;
            _canExecute = canExecute;
        }

        public event EventHandler CanExecuteChanged
        {
            add => System.Windows.Input.CommandManager.RequerySuggested += value;
            remove => System.Windows.Input.CommandManager.RequerySuggested -= value;
        }


        public bool CanExecute(object parameter) =>
            _canExecute == null || (parameter is T t && _canExecute(t));

        public void Execute(object parameter)
        {
            if (parameter is T t)
                _execute(t);
        }
    }
}
