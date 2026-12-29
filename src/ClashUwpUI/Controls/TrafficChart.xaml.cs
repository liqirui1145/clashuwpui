using System;
using System.Collections.Generic;
using System.Globalization;
using Windows.Foundation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Shapes;

namespace ClashUwpUI.Controls
{
    public sealed partial class TrafficChart : UserControl
    {
        private const int MaxSamples = 60;
        private double[] _upload = new double[0];
        private double[] _download = new double[0];

        public TrafficChart()
        {
            InitializeComponent();
        }

        public void SetSeries(IReadOnlyList<double> upload, IReadOnlyList<double> download)
        {
            _upload = Copy(upload);
            _download = Copy(download);
            Render();
        }

        private static double[] Copy(IReadOnlyList<double> source)
        {
            if (source == null || source.Count == 0)
            {
                return new double[0];
            }

            var result = new double[source.Count];
            for (int i = 0; i < source.Count; i++)
            {
                result[i] = source[i] > 0 ? source[i] : 0;
            }

            return result;
        }

        private void RootGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            Render();
        }

        private void Render()
        {
            double width = PlotCanvas.ActualWidth;
            double height = PlotCanvas.ActualHeight;
            if (width <= 1 || height <= 1)
            {
                return;
            }

            int count = Math.Max(_upload.Length, _download.Length);
            double max = 0;
            for (int i = 0; i < count; i++)
            {
                if (i < _upload.Length && _upload[i] > max) max = _upload[i];
                if (i < _download.Length && _download[i] > max) max = _download[i];
            }

            double scaleMax = NiceCeiling(max);
            ScaleText.Text = FormatSpeed(scaleMax);

            Line[] gridLines = { GridLine0, GridLine1, GridLine2, GridLine3 };
            for (int i = 0; i < gridLines.Length; i++)
            {
                double y = i == 0 ? 1 : i == gridLines.Length - 1 ? height - 1 : height * i / (gridLines.Length - 1);
                gridLines[i].X1 = 0;
                gridLines[i].X2 = width;
                gridLines[i].Y1 = y;
                gridLines[i].Y2 = y;
            }

            UploadLine.Points = BuildPoints(_upload, count, width, height, scaleMax);
            DownloadLine.Points = BuildPoints(_download, count, width, height, scaleMax);

            Visibility visibility = count >= 2 ? Visibility.Visible : Visibility.Collapsed;
            UploadLine.Visibility = visibility;
            DownloadLine.Visibility = visibility;
        }

        private static PointCollection BuildPoints(double[] data, int count, double width, double height, double scaleMax)
        {
            var points = new PointCollection();
            if (count < 2 || scaleMax <= 0)
            {
                return points;
            }

            double stepX = width / (MaxSamples - 1);
            double startX = width - (count - 1) * stepX;
            if (startX < 0)
            {
                startX = 0;
            }

            for (int i = 0; i < count; i++)
            {
                double value = i < data.Length ? data[i] : 0;
                double x = startX + i * stepX;
                double y = height - (value / scaleMax) * (height - 8) - 3;
                if (y < 3) y = 3;
                if (y > height - 3) y = height - 3;
                points.Add(new Point(x, y));
            }

            return points;
        }

        private static double NiceCeiling(double max)
        {
            if (max <= 1024)
            {
                return 1024;
            }

            double unit = Math.Pow(1024, Math.Floor(Math.Log(max, 1024)));
            double normalized = max / unit;
            double nice = normalized <= 1.05 ? 1.1 : normalized <= 2 ? 2 : normalized <= 5 ? 5 : normalized <= 10 ? 10 : normalized <= 20 ? 20 : normalized <= 50 ? 50 : 100;
            return nice * unit;
        }

        private static string FormatSpeed(double bytesPerSecond)
        {
            if (bytesPerSecond < 1024)
            {
                return Math.Round(bytesPerSecond).ToString(CultureInfo.InvariantCulture) + " B/s";
            }

            if (bytesPerSecond < 1024 * 1024)
            {
                return (bytesPerSecond / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " KB/s";
            }

            if (bytesPerSecond < 1024 * 1024 * 1024)
            {
                return (bytesPerSecond / 1024.0 / 1024.0).ToString("0.00", CultureInfo.InvariantCulture) + " MB/s";
            }

            return (bytesPerSecond / 1024.0 / 1024.0 / 1024.0).ToString("0.00", CultureInfo.InvariantCulture) + " GB/s";
        }
    }
}
