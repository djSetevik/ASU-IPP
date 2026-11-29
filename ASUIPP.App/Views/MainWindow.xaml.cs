using System;
using System.Linq;
using System.Globalization;
using System.Windows;
using ASUIPP.App.Helpers;
using ASUIPP.App.ViewModels;
using ASUIPP.Core.Data;
using ASUIPP.Core.Data.Repositories;
using ASUIPP.Core.Models;

namespace ASUIPP.App.Views
{
    public partial class MainWindow : Window
    {
        private readonly DatabaseContext _dbContext;
        private readonly AppSettings _appSettings;
        private readonly NavigationService _nav;
        private readonly SettingsRepository _settingsRepo;
        private readonly AcademicPeriodRepository _periodRepo;
        private int _activePeriodId;

        private HeadMainViewModel _headVm;

        public MainWindow(DatabaseContext dbContext, AppSettings appSettings)
        {
            InitializeComponent();

            _dbContext = dbContext;
            _appSettings = appSettings;
            _nav = new NavigationService(ContentArea);
            _settingsRepo = new SettingsRepository(dbContext);
            _periodRepo = new AcademicPeriodRepository(dbContext);
            _activePeriodId = _settingsRepo.GetActivePeriod().PeriodId;


            Title = $"АСУИПП — {(_appSettings.IsHead ? "Заведующий кафедрой" : "Преподаватель")}";
            AutoStartMenuItem.IsChecked = Helpers.AutoStartHelper.IsEnabled();

            LoadZoomLevel();
            ZoomSlider.ValueChanged += ZoomSlider_Changed;
            LoadPeriodChoices();
            ShowActiveView();
        }

        private void ShowActiveView()
        {
            if (_appSettings.IsHead)
                ShowHeadView();
            else
                ShowTeacherWorkspace(_appSettings.CurrentTeacherId);
        }

        private void LoadPeriodChoices()
        {
            var periods = _periodRepo.GetAll();
            if (_activePeriodId == 0 || new WorkRepository(_dbContext).HasUnassignedWorks())
                periods.Add(new AcademicPeriod());
            PeriodCombo.ItemsSource = periods;
            PeriodCombo.SelectedValue = _activePeriodId;
        }

        private void Period_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (!(PeriodCombo.SelectedItem is AcademicPeriod period) || period.PeriodId == _activePeriodId)
                return;

            _settingsRepo.SetActivePeriod(period.PeriodId);
            _activePeriodId = period.PeriodId;
            ShowActiveView();
            foreach (var window in Application.Current.Windows.OfType<ReminderWindow>())
                window.RefreshReminders();
        }

        private void AddPeriod_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new AddPeriodWindow(_dbContext) { Owner = this };
            if (dialog.ShowDialog() != true) return;

            LoadPeriodChoices();
            PeriodCombo.SelectedValue = dialog.CreatedPeriodId;
        }


        // ── Масштаб ──

        private void ResetZoom_Click(object sender, RoutedEventArgs e)
            => ZoomSlider.Value = 1.0;

        private void ZoomSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            ZoomHelper.Zoom = e.NewValue;
            ZoomHelper.ApplyToAll();

            try
            {
                _settingsRepo.Set("ZoomLevel", ZoomHelper.Zoom.ToString(CultureInfo.InvariantCulture));
            }
            catch { }
        }

        private void LoadZoomLevel()
        {
            double zoom = 1.0;
            try
            {
                var saved = _settingsRepo.Get("ZoomLevel");
                if (double.TryParse(saved, NumberStyles.Float, CultureInfo.InvariantCulture, out var level))
                    zoom = level;
            }
            catch { }
            ZoomHelper.Zoom = zoom;
            ZoomSlider.Value = ZoomHelper.Zoom;
            ZoomHelper.ApplyToAll();
        }

        private void RibbonTab_Changed(object sender, RoutedEventArgs e)
        {
            if (ContentArea != null) UpdateRibbon();
        }

        private void UpdateRibbon()
        {
            var isDepartment = ContentArea.Content is HeadMainWindow;
            var isWorkList = ContentArea.Content is SectionDetailView;
            var showReports = ReportsTab.IsChecked == true;
            RibbonTabs.Visibility = isDepartment ? Visibility.Collapsed : Visibility.Visible;
            HeadCommands.Visibility = isDepartment ? Visibility.Visible : Visibility.Collapsed;
            WorkCommands.Visibility = isWorkList && !showReports ? Visibility.Visible : Visibility.Collapsed;
            ReportCommands.Visibility = !isDepartment && showReports ? Visibility.Visible : Visibility.Collapsed;
            EditWorkMenu.Visibility = OpenFilesMenu.Visibility = DeleteWorkMenu.Visibility =
                WorkMenuSeparator.Visibility = isWorkList ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ShowHeadView()
        {
            _currentViewTeacherId = null;
            _headVm = new HeadMainViewModel(_dbContext, _appSettings.CurrentTeacherId);
            _headVm.GoToTeacherWorkRequested += () => ShowTeacherWorkspace(_appSettings.CurrentTeacherId);
            _headVm.TeacherSelected += ShowTeacherWorkspace;
            _headVm.ImportRequested += DoImportArchives;

            HeadCommands.DataContext = _headVm;
            WorkCommands.DataContext = null;
            _nav.NavigateTo(new HeadMainWindow { DataContext = _headVm });
            HomeTab.IsChecked = true;
            UpdateRibbon();
        }

        private void ShowTeacherWorkspace(string teacherId)
        {
            var first = new ReferenceRepository(_dbContext).GetAllSections().FirstOrDefault();
            if (first == null)
                ShowSections(teacherId);
            else
                ShowSectionDetail(teacherId, first.SectionId);
        }

        private void ShowSections(string teacherId)
        {
            _currentViewTeacherId = teacherId;
            WorkCommands.DataContext = null;
            var vm = new SectionsViewModel(_dbContext, teacherId);
            vm.SectionSelected += sectionId => ShowSectionDetail(teacherId, sectionId);
            var view = new SectionsView { DataContext = vm };
            if (_appSettings.IsHead)
                view.ShowBackButton(ShowHeadView);

            _nav.NavigateTo(view);
            UpdateRibbon();
        }

        private void ShowSectionDetail(string teacherId, int sectionId)
        {
            _currentViewTeacherId = teacherId;
            var refRepo = new ReferenceRepository(_dbContext);
            var vm = new SectionDetailViewModel(_dbContext, teacherId, sectionId);
            vm.GoBackRequested += () => ShowSections(teacherId);
            vm.SectionSelected += id => ShowSectionDetail(teacherId, id);

            vm.AddWorkRequested += () =>
            {
                var picker = new WorkItemPickerWindow(refRepo.GetWorkItemsBySection(sectionId)) { Owner = this };
                if (picker.ShowDialog() == true)
                    vm.AddWork(picker.SelectedWorkItem, picker.WorkName, picker.Points, picker.DueDate);
            };

            vm.EditWorkRequested += work =>
            {
                var editor = new EditWorkWindow(work, work.WorkItem ?? refRepo.GetWorkItem(work.SectionId, work.ItemId),
                    refRepo.GetWorkItemsBySection(sectionId)) { Owner = this };
                if (editor.ShowDialog() == true)
                    vm.UpdateWork(work.WorkId, editor.EditedWorkName, editor.EditedPoints, editor.EditedDueDate,
                        editor.EditedStatus, editor.EditedWorkItem, editor.PendingAttachmentPaths);
            };

            WorkCommands.DataContext = vm;
            EditWorkMenu.DataContext = OpenFilesMenu.DataContext = DeleteWorkMenu.DataContext = vm;
            _nav.NavigateTo(new SectionDetailView { DataContext = vm });
            UpdateRibbon();
        }

        // Текущий teacherId для отчётов
        private string _currentViewTeacherId;

        private void Report_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_currentViewTeacherId)) return;
            try
            {
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Сохранить индивидуальный отчёт",
                    Filter = "Excel (*.xlsx)|*.xlsx",
                    FileName = $"Индивидуальный_отчёт_{DateTime.Now:yyyy-MM-dd}.xlsx"
                };
                if (dialog.ShowDialog() != true) return;

                var reportService = new Core.Services.ReportService(_dbContext);
                var dir = System.IO.Path.GetDirectoryName(dialog.FileName);
                var filePath = reportService.GeneratePersonalReport(_currentViewTeacherId, dir);

                if (filePath != dialog.FileName && System.IO.File.Exists(filePath))
                {
                    if (System.IO.File.Exists(dialog.FileName)) System.IO.File.Delete(dialog.FileName);
                    System.IO.File.Move(filePath, dialog.FileName);
                    filePath = dialog.FileName;
                }

                var result = MessageBox.Show($"Отчёт сохранён.\n{filePath}\n\nОткрыть файл?", "АСУИПП", MessageBoxButton.YesNo);
                if (result == MessageBoxResult.Yes)
                    System.Diagnostics.Process.Start(filePath);
            }
            catch (Exception ex) { MessageBox.Show($"Не удалось сохранить отчёт.\n{ex.Message}", "АСУИПП"); }
        }

        private void Help_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var helpPath = System.IO.Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory, "ASUIPP_Manual.docx");

                if (!System.IO.File.Exists(helpPath))
                {
                    MessageBox.Show("Файл справки не найден.\nОжидается: " + helpPath, "АСУИПП");
                    return;
                }

                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = helpPath,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Не удалось открыть справку: {ex.Message}", "АСУИПП");
            }
        }

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_currentViewTeacherId)) return;
            try
            {
                var saveDialog = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Сохранить архив работ",
                    Filter = "ZIP (*.zip)|*.zip",
                    FileName = $"ASUIPP_{DateTime.Now:yyyy-MM-dd}.zip"
                };
                if (saveDialog.ShowDialog() != true) return;

                var dir = System.IO.Path.GetDirectoryName(saveDialog.FileName);
                var exportService = new Core.Services.ExportService(
                    new Core.Data.Repositories.WorkRepository(_dbContext),
                    new Core.Data.Repositories.TeacherRepository(_dbContext),
                    new Core.Data.Repositories.SettingsRepository(_dbContext));
                var filePath = exportService.Export(_currentViewTeacherId, dir);

                if (filePath != saveDialog.FileName && System.IO.File.Exists(filePath))
                {
                    if (System.IO.File.Exists(saveDialog.FileName)) System.IO.File.Delete(saveDialog.FileName);
                    System.IO.File.Move(filePath, saveDialog.FileName);
                }

                MessageBox.Show($"Архив сохранён.\n{saveDialog.FileName}", "АСУИПП");
            }
            catch (Exception ex) { MessageBox.Show($"Не удалось сохранить архив.\n{ex.Message}", "АСУИПП"); }
        }


        // ── Импорт архивов ──

        private void DoImportArchives()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Выберите архивы преподавателей",
                Filter = "ZIP-архивы (*.zip)|*.zip",
                Multiselect = true
            };
            if (dialog.ShowDialog() != true) return;

            int imported = 0, errors = 0;
            foreach (var zipPath in dialog.FileNames)
            {
                try
                {
                    new Core.Services.ImportService(_dbContext).Import(zipPath);
                    imported++;
                }
                catch (Exception ex)
                {
                    errors++;
                    System.Diagnostics.Debug.WriteLine($"Import error: {ex.Message}");
                }
            }

            var msg = $"Импортировано архивов: {imported}";
            if (errors > 0) msg += $"\nОшибок: {errors}";
            MessageBox.Show(msg, "Импорт завершён");
            LoadPeriodChoices();
            _headVm?.LoadTeachers();
        }

        // ── Меню ──

        private void AutoStart_Click(object sender, RoutedEventArgs e)
            => Helpers.AutoStartHelper.SetEnabled(AutoStartMenuItem.IsChecked);

        private void Logout_Click(object sender, RoutedEventArgs e)
        {
            var app = Application.Current as App;
            app?.SwitchUser();
        }

        private void ResetSettings_Click(object sender, RoutedEventArgs e)
        {
            var result = MessageBox.Show(
                "Это удалит ВСЕ данные и настройки.\nПродолжить?",
                "АСУИПП — Сброс", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (result != MessageBoxResult.Yes) return;

            try
            {
                var dbPath = DatabaseContext.DefaultDbPath;
                _dbContext.Dispose();
                if (System.IO.File.Exists(dbPath))
                    System.IO.File.Delete(dbPath);

                var filesDir = Core.Helpers.FileHelper.FilesRoot;
                if (System.IO.Directory.Exists(filesDir))
                    System.IO.Directory.Delete(filesDir, true);

                MessageBox.Show("Настройки сброшены. Приложение будет перезапущено.", "АСУИПП");
                System.Diagnostics.Process.Start(
                    System.Reflection.Assembly.GetExecutingAssembly().Location);
                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка: {ex.Message}", "АСУИПП");
            }
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (Tag is string s && s == "FORCE_CLOSE")
            {
                e.Cancel = false;
                return;
            }
            e.Cancel = true;
            Hide();
        }
    }
}
