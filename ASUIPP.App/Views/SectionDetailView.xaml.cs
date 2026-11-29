using System.Windows.Controls;
using System.Windows.Input;
using ASUIPP.App.ViewModels;
using ASUIPP.Core.Models;

namespace ASUIPP.App.Views
{
    public partial class SectionDetailView : UserControl
    {
        public SectionDetailView()
        {
            InitializeComponent();
        }

        private void SectionPicker_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (e.AddedItems.Count > 0 && e.AddedItems[0] is Section section &&
                DataContext is SectionDetailViewModel viewModel)
                viewModel.SelectSection(section.SectionId);
        }

        private void WorkGrid_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is System.Windows.DependencyObject element &&
                ItemsControl.ContainerFromElement(WorksGrid, element) is DataGridRow row)
                OpenWork(row.Item);
        }

        private void WorkGrid_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && OpenWork(WorksGrid.SelectedItem))
                e.Handled = true;
        }

        private bool OpenWork(object work)
        {
            if (!(DataContext is SectionDetailViewModel viewModel) || !viewModel.EditWorkCommand.CanExecute(work))
                return false;

            viewModel.EditWorkCommand.Execute(work);
            return true;
        }
    }
}
