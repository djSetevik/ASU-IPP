using System;
using System.Windows;
using System.Windows.Controls;

namespace ASUIPP.App.Views
{
    public partial class SectionsView : UserControl
    {
        private Action _back;

        public SectionsView()
        {
            InitializeComponent();
        }

        public void ShowBackButton(Action back)
        {
            _back = back;
            BackButton.Visibility = Visibility.Visible;
        }

        private void Back_Click(object sender, RoutedEventArgs e) => _back?.Invoke();
    }
}
