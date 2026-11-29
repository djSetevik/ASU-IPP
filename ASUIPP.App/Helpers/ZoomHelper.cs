using System;
using System.Windows;
using System.Windows.Media;

namespace ASUIPP.App.Helpers
{
    public static class ZoomHelper
    {
        public const double MinimumZoom = 0.7;
        public const double MaximumZoom = 1.5;

        private static double _zoom = 1.0;

        public static double Zoom
        {
            get => _zoom;
            set => _zoom = double.IsNaN(value) ? 1.0 : Math.Max(MinimumZoom, Math.Min(MaximumZoom, value));
        }

        /// <summary>
        /// Применяет текущий масштаб к окну.
        /// Вызывать в конструкторе после InitializeComponent().
        /// </summary>
        public static void Apply(Window window)
        {
            var root = window is Views.MainWindow mainWindow ? mainWindow.ZoomSurface : window.Content as FrameworkElement;
            if (root != null)
            {
                root.LayoutTransform = new ScaleTransform(_zoom, _zoom);
            }
        }

        /// <summary>
        /// Применяет масштаб ко всем открытым окнам.
        /// </summary>
        public static void ApplyToAll()
        {
            foreach (Window wnd in Application.Current.Windows)
            {
                Apply(wnd);
            }
        }
    }
}
