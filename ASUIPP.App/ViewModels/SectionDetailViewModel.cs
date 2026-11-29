using ASUIPP.App.Helpers;
using ASUIPP.Core.Data;
using ASUIPP.Core.Data.Repositories;
using ASUIPP.Core.Helpers;
using ASUIPP.Core.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Linq;

namespace ASUIPP.App.ViewModels
{
    public class SectionDetailViewModel : ViewModelBase
    {
        private readonly string _teacherId;
        private readonly int _sectionId;
        private readonly int _periodId;
        private readonly WorkRepository _workRepo;
        private readonly ReferenceRepository _refRepo;
        public int SectionId => _sectionId;
        public IReadOnlyList<Section> Sections { get; }
        public string TeacherName { get; }

        private PlannedWork _selectedWork;
        public PlannedWork SelectedWork
        {
            get => _selectedWork;
            set => SetProperty(ref _selectedWork, value);
        }

        private int _sectionPoints;
        public int SectionPoints
        {
            get => _sectionPoints;
            set => SetProperty(ref _sectionPoints, value);
        }

        public ObservableCollection<PlannedWork> Works { get; }
            = new ObservableCollection<PlannedWork>();

        public RelayCommand AddWorkCommand { get; }
        public RelayCommand<PlannedWork> AttachFileCommand { get; }
        public RelayCommand<PlannedWork> DeleteWorkCommand { get; }
        public RelayCommand<PlannedWork> OpenFilesCommand { get; }
        public RelayCommand GoBackCommand { get; }

        public RelayCommand<PlannedWork> EditWorkCommand { get; }

        public event Action<PlannedWork> EditWorkRequested;

        public event Action GoBackRequested;
        public event Action AddWorkRequested;
        public event Action<int> SectionSelected;

        public SectionDetailViewModel(DatabaseContext dbContext, string teacherId, int sectionId)
        {
            _teacherId = teacherId;
            _sectionId = sectionId;
            _periodId = new SettingsRepository(dbContext).GetActivePeriod().PeriodId;
            _workRepo = new WorkRepository(dbContext);
            _refRepo = new ReferenceRepository(dbContext);
            Sections = _refRepo.GetAllSections();
            TeacherName = new TeacherRepository(dbContext).GetById(teacherId)?.ShortName;

            AttachFileCommand = new RelayCommand<PlannedWork>(work =>
            {
                var files = BrowseAttachmentFiles(Application.Current.MainWindow);
                if (files.Length == 0) return;

                StoreAttachments(work, files);
                LoadData();
            }, work => work != null);

            AddWorkCommand = new RelayCommand(() => AddWorkRequested?.Invoke(), () => _periodId > 0);

            DeleteWorkCommand = new RelayCommand<PlannedWork>(work =>
            {
                var result = System.Windows.MessageBox.Show(
                    $"Удалить работу \"{work.WorkName}\"?",
                    "Подтверждение", System.Windows.MessageBoxButton.YesNo);
                if (result == System.Windows.MessageBoxResult.Yes)
                {
                    FileHelper.DeleteWorkFiles(_teacherId, work.WorkId);
                    _workRepo.Delete(work.WorkId);
                    LoadData();
                }
            }, work => work != null);

            OpenFilesCommand = new RelayCommand<PlannedWork>(work =>
            {
                var dir = FileHelper.GetWorkFilesDir(_teacherId, work.WorkId);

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
            }, work => work != null);

            EditWorkCommand = new RelayCommand<PlannedWork>(work => EditWorkRequested?.Invoke(work), work => work != null);
            GoBackCommand = new RelayCommand(() => GoBackRequested?.Invoke());

            LoadData();
        }

        public void SelectSection(int sectionId)
        {
            if (sectionId != _sectionId)
                SectionSelected?.Invoke(sectionId);
        }

        internal static string[] BrowseAttachmentFiles(Window owner)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Выберите подтверждающие файлы",
                Filter = "Изображения и документы|*.jpg;*.jpeg;*.png;*.pdf|Все файлы|*.*",
                Multiselect = true
            };
            var result = owner?.IsVisible == true ? dialog.ShowDialog(owner) : dialog.ShowDialog();
            return result == true ? dialog.FileNames : Array.Empty<string>();
        }

        private void StoreAttachments(PlannedWork work, IEnumerable<string> paths)
        {
            var errors = new List<string>();
            foreach (var path in paths)
            {
                try
                {
                    var stored = FileHelper.CopyFileToStorage(path, work.TeacherId, work.WorkId);
                    try
                    {
                        _workRepo.InsertFile(new AttachedFile
                        {
                            WorkId = work.WorkId,
                            FileName = Path.GetFileName(stored),
                            FilePath = stored,
                            FileType = FileHelper.GetFileType(path)
                        });
                    }
                    catch
                    {
                        FileHelper.DeleteStoredFile(stored);
                        throw;
                    }
                }
                catch (Exception ex)
                {
                    errors.Add($"{Path.GetFileName(path)} — {ex.Message}");
                }
            }

            if (errors.Count > 0)
                MessageBox.Show("Не удалось прикрепить файлы.\n\n" + string.Join("\n", errors), "АСУИПП",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        public void LoadData()
        {
            var selectedId = SelectedWork?.WorkId;
            var works = _workRepo.GetByTeacherSectionAndPeriod(_teacherId, _sectionId, _periodId);

            // Подгружаем WorkItem для отображения названия пункта
            foreach (var work in works)
            {
                work.WorkItem = _refRepo.GetWorkItem(work.SectionId, work.ItemId);
            }

            Works.Clear();
            foreach (var w in works)
                Works.Add(w);
            SelectedWork = works.FirstOrDefault(w => w.WorkId == selectedId);

            SectionPoints = System.Math.Min(
                Works.Sum(w => w.Points),
                Core.Helpers.PointsLimits.MaxPerSection);
        }

        public void AddWork(WorkItem item, string workName, int points, DateTime? dueDate)
        {
            if (_periodId == 0)
                throw new InvalidOperationException("Выберите семестр для новой работы.");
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
            SelectedWork = work;
            LoadData();
        }

        public void UpdateWork(string workId, string workName, int points,
            DateTime? dueDate, WorkStatus status, WorkItem newItem, IEnumerable<string> attachmentPaths = null)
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
            if (attachmentPaths != null)
                StoreAttachments(work, attachmentPaths);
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
            if (parameter is T t && CanExecute(t))
                _execute(t);
        }
    }
}
