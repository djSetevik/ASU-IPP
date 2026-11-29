using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using ASUIPP.App.ViewModels;
using ASUIPP.Core.Helpers;
using ASUIPP.Core.Models;

namespace ASUIPP.App.Views
{
    public partial class EditWorkWindow : Window
    {
        private readonly List<WorkItemDisplay> _allItems;
        private readonly WorkItem _originalItem;
        private readonly WorkStatus _originalStatus;
        private readonly ObservableCollection<AttachmentDisplay> _attachments = new ObservableCollection<AttachmentDisplay>();

        public string EditedWorkName { get; private set; }
        public int EditedPoints { get; private set; }
        public DateTime? EditedDueDate { get; private set; }
        public WorkStatus EditedStatus { get; private set; }
        public WorkItem EditedWorkItem { get; private set; }
        public IEnumerable<string> PendingAttachmentPaths =>
            _attachments.Where(file => file.IsPending).Select(file => file.FullPath);

        public EditWorkWindow(PlannedWork work, WorkItem currentWorkItem, List<WorkItem> allSectionItems)
        {
            InitializeComponent();
            Helpers.ZoomHelper.Apply(this);
            MaxHeight = SystemParameters.WorkArea.Height;

            _originalItem = currentWorkItem;
            _originalStatus = work.Status;
            _allItems = allSectionItems.Select(item => new WorkItemDisplay
            {
                WorkItem = item,
                DisplayText = $"{item.DisplayId}  {item.Name}"
            }).ToList();
            ItemsList.ItemsSource = _allItems;
            ItemsList.SelectedItem = _allItems.FirstOrDefault(display => display.WorkItem.ItemId == work.ItemId);

            WorkNameBox.Text = work.WorkName;
            PointsBox.Text = work.Points.ToString();
            DueDatePicker.SelectedDate = work.DueDate;
            StatusCombo.ItemsSource = Enum.GetValues(typeof(WorkStatus));
            StatusCombo.SelectedItem = work.Status;

            foreach (var file in work.AttachedFiles)
                _attachments.Add(new AttachmentDisplay
                {
                    FileName = file.FileName,
                    FullPath = FileHelper.GetFullFilePath(file.FilePath)
                });

            AttachmentList.ItemsSource = _attachments;
            RefreshAttachments();
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_allItems == null) return;

            var selected = ItemsList.SelectedItem;
            var query = SearchBox.Text.Trim();
            ItemsList.ItemsSource = _allItems.Where(item =>
                item.DisplayText.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList();
            ItemsList.SelectedItem = selected;
        }

        private void ItemsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var item = (ItemsList.SelectedItem as WorkItemDisplay)?.WorkItem ?? _originalItem;
            MaxPointsLabel.Text = item == null ? "" : PointsValidator.GetDisplayString(item.MaxPoints, item.MaxPointsNumeric);
        }

        private void Attach_Click(object sender, RoutedEventArgs e)
        {
            AddPendingAttachments(SectionDetailViewModel.BrowseAttachmentFiles(this));
        }

        internal void AddPendingAttachments(IEnumerable<string> files)
        {
            var pending = new HashSet<string>(PendingAttachmentPaths, StringComparer.OrdinalIgnoreCase);
            foreach (var path in files)
            {
                if (!pending.Add(path)) continue;
                _attachments.Add(new AttachmentDisplay
                {
                    FileName = Path.GetFileName(path),
                    FullPath = path,
                    IsPending = true
                });
            }

            RefreshAttachments();
        }

        private void RefreshAttachments()
        {
            EmptyAttachments.Visibility = _attachments.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OpenAttachment_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Hyperlink link) || !(link.Tag is string path)) return;

            try
            {
                if (!File.Exists(path))
                    throw new FileNotFoundException("Файл отсутствует.");
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Не удалось открыть файл.\n{ex.Message}", "АСУИПП");
            }
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(WorkNameBox.Text))
            {
                MessageBox.Show(this, "Введите название работы.", "АСУИПП");
                return;
            }

            if (!int.TryParse(PointsBox.Text, out var points))
            {
                MessageBox.Show(this, "Введите корректное количество баллов.", "АСУИПП");
                return;
            }

            var item = (ItemsList.SelectedItem as WorkItemDisplay)?.WorkItem ?? _originalItem;
            if (item != null && !PointsValidator.Validate(points, item.MaxPointsNumeric))
            {
                var range = PointsValidator.GetDisplayString(item.MaxPoints, item.MaxPointsNumeric);
                MessageBox.Show(this, $"Баллы должны быть в допустимом диапазоне: {range}", "АСУИПП");
                return;
            }

            EditedWorkName = WorkNameBox.Text.Trim();
            EditedPoints = points;
            EditedDueDate = DueDatePicker.SelectedDate;
            EditedStatus = StatusCombo.SelectedItem is WorkStatus status ? status : _originalStatus;
            EditedWorkItem = item;
            DialogResult = true;
        }

        private class WorkItemDisplay
        {
            public WorkItem WorkItem { get; set; }
            public string DisplayText { get; set; }
        }

        private class AttachmentDisplay
        {
            public string FileName { get; set; }
            public string FullPath { get; set; }
            public bool IsPending { get; set; }
            public string Status => IsPending ? " · будет добавлен при сохранении" : "";
        }
    }
}
