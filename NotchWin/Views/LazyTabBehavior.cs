using System.Windows;
using System.Windows.Controls;

namespace NotchWin.Views
{
    /// <summary>
    /// Menunda pembuatan visual tree tab sekunder hingga tab benar-benar ditampilkan pertama kali,
    /// sehingga RAM startup dan jumlah elemen visual awal tetap minimal.
    /// </summary>
    public static class LazyTabBehavior
    {
        public static readonly DependencyProperty DeferredTemplateProperty =
            DependencyProperty.RegisterAttached(
                "DeferredTemplate",
                typeof(DataTemplate),
                typeof(LazyTabBehavior),
                new PropertyMetadata(null, OnDeferredTemplateChanged));

        public static DataTemplate? GetDeferredTemplate(DependencyObject obj) =>
            (DataTemplate?)obj.GetValue(DeferredTemplateProperty);

        public static void SetDeferredTemplate(DependencyObject obj, DataTemplate? value) =>
            obj.SetValue(DeferredTemplateProperty, value);

        private static void OnDeferredTemplateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not ContentControl host) return;

            host.IsVisibleChanged -= Host_IsVisibleChanged;
            if (e.NewValue is DataTemplate tpl)
            {
                if (host.IsVisible && host.ContentTemplate == null)
                {
                    host.ContentTemplate = tpl;
                }
                else
                {
                    host.IsVisibleChanged += Host_IsVisibleChanged;
                }
            }
        }

        private static void Host_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is ContentControl host && e.NewValue is true && host.ContentTemplate == null)
            {
                var tpl = GetDeferredTemplate(host);
                if (tpl != null)
                {
                    host.ContentTemplate = tpl;
                    host.IsVisibleChanged -= Host_IsVisibleChanged;
                }
            }
        }
    }
}
