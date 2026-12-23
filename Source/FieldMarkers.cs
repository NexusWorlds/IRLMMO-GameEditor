using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private void MarkRecord(FrameworkElement container, ContentRecord record)
    {
        FieldMarkers.Track(container, source =>
        {
            var row = source is ClassAbility or TalentTree or TalentNode ? (ContentRecord)source : record;
            return row;
        }, row => new RecordDelivery(baseline, row, kind =>
            ContentFiles.DungeonOnlyKeys(working, dungeonProject.Dungeons).Contains((kind, row.Id))));
    }

    private FrameworkElement? indicatedField;
    internal void Indicate(FrameworkElement field, FieldDelivery? route)
    {
        if (route == null && indicatedField != field) return;
        indicatedField = route == null ? null : field;
        DeliveryHint.Text = route?.Title ?? "";
        DeliveryHint.Visibility = route == null ? Visibility.Collapsed : Visibility.Visible;
        DeliveryHint.ToolTip = route?.Steps;
        if (route != null) DeliveryHint.Foreground = (Brush)FindResource("Route" + route.Kind);
    }
}

// Limit markers to editor forms. Search bars, preview tools, login and release controls stay neutral.
internal sealed class FieldMarkers
{
    private static readonly DependencyProperty ScopeProperty = DependencyProperty.RegisterAttached(
        "Scope", typeof(FieldMarkers), typeof(FieldMarkers), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits, ScopeChanged));

    // WPF skips Loaded broadcasts on leaf controls with no instance listener.
    private static void ScopeChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not FrameworkElement input || input is not (TextBox or ComboBox or CheckBox or Slider or DataGridCell)) return;
        if (args.OldValue != null) input.Loaded -= EditorInputHelp.LoadField;
        if (args.NewValue != null) input.Loaded += EditorInputHelp.LoadField;
    }

    private readonly HashSet<Stripe> visible = [];
    private readonly Dictionary<ContentRecord,RecordDelivery> reviews = new(ReferenceEqualityComparer.Instance);
    private readonly FieldDelivery? fixedRoute;
    private readonly Func<object,ContentRecord>? owner;
    private readonly Func<ContentRecord,RecordDelivery>? review;
    private readonly DispatcherTimer? pending;

    internal static void Mark(FrameworkElement form, FieldDelivery route) =>
        form.SetValue(ScopeProperty, new FieldMarkers(route));

    internal static void Track(FrameworkElement form, Func<object,ContentRecord> owner, Func<ContentRecord,RecordDelivery> review) =>
        form.SetValue(ScopeProperty, new FieldMarkers(form, owner, review));

    private FieldMarkers(FieldDelivery route) => fixedRoute = route;
    private FieldMarkers(FrameworkElement form, Func<object,ContentRecord> owner, Func<ContentRecord,RecordDelivery> review)
    {
        this.owner = owner;
        this.review = review;
        pending = new DispatcherTimer(DispatcherPriority.Background, form.Dispatcher) { Interval = TimeSpan.FromMilliseconds(130) };
        pending.Tick += (_,_) => Refresh();
        form.AddHandler(Binding.SourceUpdatedEvent, new EventHandler<DataTransferEventArgs>(Changed), true);
        form.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(Changed), true);
        form.AddHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler(Changed), true);
        form.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler(Changed), true);
        form.Unloaded += (_,_) => { pending.Stop(); reviews.Clear(); };
        void Changed(object? sender, EventArgs args) => Queue();
    }

    private void Queue() => pending?.Start();
    private void Refresh()
    {
        pending?.Stop();
        reviews.Clear();
        foreach (var stripe in visible.ToArray()) stripe.UpdateRoute();
    }

    internal static void Attach(FrameworkElement input, string? property)
    {
        if (input.GetValue(ScopeProperty) is not FieldMarkers scope ||
            input is DataGridCell { IsReadOnly:true } or TextBox { IsReadOnly:true } ||
            string.IsNullOrWhiteSpace(property) && scope.fixedRoute == null ||
            AdornerLayer.GetAdornerLayer(input) is not {} layer ||
            layer.GetAdorners(input)?.OfType<Stripe>().Any() == true) return;
        var stripe = new Stripe(scope, input, property ?? "", layer);
        scope.visible.Add(stripe);
        layer.Add(stripe);
        stripe.UpdateRoute();
    }

    private FieldDelivery? Route(object? source, string property)
    {
        if (fixedRoute != null) return fixedRoute.WithArtNote(property);
        if (source == null || source == BindingOperations.DisconnectedSource) return null;
        var row = owner!(source);
        if (!reviews.TryGetValue(row, out var info))
            reviews[row] = info = review!(row);
        return info.For(source, property);
    }

    internal sealed class Stripe : Adorner
    {
        private readonly FieldMarkers scope;
        private readonly FrameworkElement input;
        private readonly AdornerLayer layer;
        private readonly string property;
        private readonly TextBlock explanation = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,7,0,0) };
        private readonly string originalHelp;
        private MainWindow? indicatedWindow;
        internal FieldDelivery? Route { get; private set; }

        internal Stripe(FieldMarkers scope, FrameworkElement input, string property, AdornerLayer layer) : base(input)
        {
            this.scope = scope;
            this.input = input;
            this.layer = layer;
            this.property = property;
            IsHitTestVisible = false;
            IsClipEnabled = input is not CheckBox;
            SnapsToDevicePixels = true;
            originalHelp = AutomationProperties.GetHelpText(input);
            if (input.ToolTip is StackPanel help) help.Children.Add(explanation);
            input.DataContextChanged += ContextChanged;
            input.IsKeyboardFocusWithinChanged += FocusChanged;
            input.MouseEnter += Enter;
            input.MouseLeave += Leave;
            input.Unloaded += Remove;
        }

        private void ContextChanged(object sender, DependencyPropertyChangedEventArgs args)
        {
            UpdateRoute();
            scope.Queue();
        }

        private void FocusChanged(object sender, DependencyPropertyChangedEventArgs args) => Indicate(input.IsKeyboardFocusWithin || input.IsMouseOver);
        private void Enter(object sender, System.Windows.Input.MouseEventArgs args) => Indicate(true);
        private void Leave(object sender, System.Windows.Input.MouseEventArgs args) => Indicate(input.IsKeyboardFocusWithin);
        private void Indicate(bool active)
        {
            if (active) indicatedWindow = Window.GetWindow(input) as MainWindow;
            indicatedWindow?.Indicate(input, active ? Route : null);
            if (!active) indicatedWindow = null;
        }

        internal void UpdateRoute()
        {
            var next = scope.Route(input.DataContext, property);
            if (next == Route) return;
            Route = next;
            explanation.Visibility = next == null ? Visibility.Collapsed : Visibility.Visible;
            explanation.Text = next == null ? "" : next.Title + "\n" + next.Steps;
            explanation.Foreground = Ink(next?.Kind);
            AutomationProperties.SetHelpText(input, (originalHelp + " " + explanation.Text).Trim());
            if (input.IsKeyboardFocusWithin || input.IsMouseOver) Indicate(true);
            InvalidateVisual();
        }

        private void Remove(object sender, RoutedEventArgs args)
        {
            Indicate(false);
            input.Unloaded -= Remove;
            input.MouseLeave -= Leave;
            input.MouseEnter -= Enter;
            input.DataContextChanged -= ContextChanged;
            input.IsKeyboardFocusWithinChanged -= FocusChanged;
            if (explanation.Parent is Panel panel) panel.Children.Remove(explanation);
            AutomationProperties.SetHelpText(input, originalHelp);
            scope.visible.Remove(this);
            layer.Remove(this);
        }

        // A deeper green keeps the thin marker visible on light input backgrounds.
        private static readonly SolidColorBrush ServerInk = CreateServerInk();
        private static SolidColorBrush CreateServerInk()
        {
            var brush = new SolidColorBrush(Color.FromRgb(0x00, 0x9A, 0x22));
            brush.Freeze();
            return brush;
        }

        private static SolidColorBrush Ink(DeliveryKind? kind) => kind switch
        {
            DeliveryKind.Server => ServerInk,
            DeliveryKind.Packs => Brushes.RoyalBlue,
            _ => Brushes.DarkGoldenrod
        };

        protected override void OnRender(DrawingContext drawing)
        {
            if (Route == null || ActualHeight < 6 || ActualWidth < 4) return;
            if (input is DataGridCell)
            {
                // Table text can start at the very first pixel. Use the lower edge instead.
                var width = Math.Min(18, ActualWidth - 2);
                drawing.DrawRoundedRectangle(Ink(Route.Kind), null,
                    new Rect(Math.Round((ActualWidth-width)/2), ActualHeight-2, width, 2), 1, 1);
                if(Route.Blocked)drawing.DrawRectangle(Ink(DeliveryKind.Manual),null,new Rect(ActualWidth/2,ActualHeight-2,width/2,2));
                return;
            }
            var height = Math.Min(18, ActualHeight - 4);
            drawing.DrawRoundedRectangle(Ink(Route.Kind), null,
                new Rect(input is CheckBox ? -5 : 0, Math.Round((ActualHeight - height) / 2), 3, height), 1.5, 1.5);
            if(Route.Blocked)drawing.DrawRoundedRectangle(Ink(DeliveryKind.Manual),null,
                new Rect(input is CheckBox ? -5 : 0,ActualHeight/2,3,height/2),1,1);
        }
    }
}
