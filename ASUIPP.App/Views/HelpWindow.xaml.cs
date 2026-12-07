using System.Windows;

namespace ASUIPP.App.Views
{
    public partial class HelpWindow : Window
    {
        public HelpWindow()
        {
            InitializeComponent();
            Helpers.ZoomHelper.Apply(this);
        }
    }
}
