using System;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Threading;
using System.Timers;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace VirtualizingItemsPanelScrollByPixel
{
    public class VirtualizingItemsPanel : UserControl
    {
        private readonly SemaphoreSlim _refreshSemaphore = new SemaphoreSlim(1, 1);

        private int _topItemIndex;
        private int _viewCount;
        private double _scrollViewCount;
        private double _scrollOffset;
        private double _panelOffset;
        private readonly System.Timers.Timer _refreshDelay = new System.Timers.Timer(3);

        private Grid _controlGrid;
        private StackPanel _contentContainer;
        private StackPanel _itemsPanel;
        private Border _itemsBorder;
        private ScrollBar _itemsVsb;
        private ScrollBar _itemsHsb;

        private Orientation _orientation = Orientation.Vertical;
        private bool _scrollable = true;
        private bool _reverse = false;

        private DataTemplate _itemTemplate;

        private CollectionManager _itemsCollectionManager;


        public event EventHandler ViewRefreshed;

        public event EventHandler ItemsSourceChanged;

        public event ScrollEventHandler VerticalScroll;

        public event ScrollEventHandler HorizontalScroll;

        public double VerticalScrollValue
        {
            get => _itemsVsb.Value;
            set
            {
                if (_itemsVsb.Value != value)
                {
                    _itemsVsb.Value = value; ItemsVSB_Scroll(null, null);
                }
            }
        }

        public double HorizontalScrollValue
        {
            get => _itemsHsb.Value;
            set
            {
                if (_itemsHsb.Value != value)
                {
                    _itemsHsb.Value = value; ItemsHSB_Scroll(null, null);
                }
            }
        }

        public Orientation Orientation
        {
            get => _orientation;
            set
            {
                if (value != _orientation)
                {
                    _orientation = value; RefreshOrientation();
                }
            }
        }

        public bool Scrollable
        {
            get => _scrollable;
            set
            {
                if (value != _scrollable)
                {
                    _scrollable = value; RefreshOrientation();
                }
            }
        }

        public bool Reverse
        {
            get => _reverse;
            set
            {
                if (value != _reverse)
                {
                    _reverse = value; RefreshOrientation();
                }
            }
        }

        private void RefreshOrientation()
        {
            if (_orientation == Orientation.Vertical)
            {
                _itemsHsb.Value = 0;
                _itemsHsb.Visibility = _scrollable ? Visibility.Visible : Visibility.Collapsed;
                _itemsVsb.Visibility = Visibility.Visible;
            }
            else
            {
                _itemsHsb.Visibility = Visibility.Visible;
                _itemsVsb.Visibility = _scrollable ? Visibility.Visible : Visibility.Collapsed;
                _itemsVsb.Value = 0;
            }
            _itemsPanel.Orientation = _orientation;
            _contentContainer.Orientation = _orientation == Orientation.Vertical ? (_scrollable ? Orientation.Horizontal : Orientation.Vertical) : (_scrollable ? Orientation.Vertical : Orientation.Horizontal);

            _itemsHsb.RenderTransform = _itemsVsb.RenderTransform = null;
            (_orientation == Orientation.Vertical ? _itemsVsb : _itemsHsb).RenderTransform = new RotateTransform() { Angle = _reverse ? 180 : 0 };
            Refresh();
        }

        public DataTemplate ItemTemplate { get => _itemTemplate; set => SetValue(ItemTemplateProperty, value); }

        public static readonly DependencyProperty ItemTemplateProperty = DependencyProperty.Register(
            nameof(ItemTemplate),
            typeof(DataTemplate),
            typeof(VirtualizingItemsPanel),
            new FrameworkPropertyMetadata(null,
                FrameworkPropertyMetadataOptions.AffectsMeasure,
                (o, e) => ((VirtualizingItemsPanel)o).ItemTemplateChange(e.NewValue as DataTemplate)));

        private void ItemTemplateChange(DataTemplate value)
        {
            _itemTemplate = value;
            ClearChild();
        }


        public object ItemsSource { get => _itemsCollectionManager?.Source; set => SetValue(ItemsSourceProperty, value); }

        public static readonly DependencyProperty ItemsSourceProperty = DependencyProperty.Register(
            nameof(ItemsSource),
            typeof(object),
            typeof(VirtualizingItemsPanel),
            new FrameworkPropertyMetadata(null,
                FrameworkPropertyMetadataOptions.AffectsMeasure,
                (o, e) => ((VirtualizingItemsPanel)o).ItemsSourceChange(e.NewValue)));

        private void ItemsSourceChange(object value)
        {
            if (_itemsCollectionManager != null)
            {
                _itemsCollectionManager.CollectionChanged -= ItemCollectionManagerCollectionManagerChanged;
                ClearChild();
                _itemsCollectionManager.Dispose();
            }
            if (value != null)
            {
                _itemsCollectionManager = new CollectionManager(value);
                _itemsCollectionManager.CollectionChanged += ItemCollectionManagerCollectionManagerChanged;
            }
            else
            {
                _itemsCollectionManager = null;
            }

            ItemsSourceChanged?.Invoke(this, null);
            Refresh();
        }


        public void ScrollIntoView(object item)
        {
            if (item == null)
            {
                return;
            }

            ScrollIntoView(_itemsCollectionManager.IndexOf(item));
        }

        public void ScrollIntoView(int index)
        {
            if (_itemsCollectionManager == null)
            {
                return;
            }

            index = _itemsCollectionManager.CheckIndex(index);
            int endIndex = _topItemIndex + _viewCount - 1;
            if (index <= _topItemIndex)
            {
                _topItemIndex = index;
                RefreshInvoke(1);
            }
            else if (index >= endIndex)
            {
                _topItemIndex = index;
                RefreshInvoke(2);
            }
        }


        public VirtualizingItemsPanel()
        {
            InitControls();
            SizeChanged += BigList_SizeChanged;
            _refreshDelay.AutoReset = false;
            _refreshDelay.Elapsed += RefreshTimer_Elapsed;
        }

        private void InitControls()
        {
            SnapsToDevicePixels = true;
            ClipToBounds = true;
            Focusable = true;

            FocusVisualStyle = null;
            //BorderThickness = new Thickness(1);
            //BorderBrush = Brushes.Blue;

            //сетка элемента
            _controlGrid = new Grid();
            _controlGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _controlGrid.RowDefinitions.Add(new RowDefinition());
            _controlGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _controlGrid.ColumnDefinitions.Add(new ColumnDefinition());
            _controlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Content = _controlGrid;

            //панель элементов
            _itemsPanel = new StackPanel();
            _contentContainer = new StackPanel() { ClipToBounds = true };
            _contentContainer.Children.Add(_itemsPanel);

            _itemsBorder = new Border() { AllowDrop = true, Background = new SolidColorBrush(new Color { A = 0, B = 0, R = 0, G = 0 }) };
            //ItemsBorder.BorderThickness = new Thickness(1);
            //ItemsBorder.BorderBrush = Brushes.Blue;
            _itemsBorder.MouseWheel += ItemsBorder_MouseWheel;
            _itemsBorder.Child = _contentContainer;
            Grid.SetRow(_itemsBorder, 1);
            _controlGrid.Children.Add(_itemsBorder);

            //скруллы
            _itemsVsb = new ScrollBar { Orientation = Orientation.Vertical, LargeChange = 10, SmallChange = 3, RenderTransformOrigin = new Point(0.5, 0.5) };
            Grid.SetRow(_itemsVsb, 1);
            Grid.SetColumn(_itemsVsb, 1);
            _itemsVsb.Scroll += ItemsVSB_Scroll;
            _controlGrid.Children.Add(_itemsVsb);

            _itemsHsb = new ScrollBar { Orientation = Orientation.Horizontal, LargeChange = 10, SmallChange = 3, RenderTransformOrigin = new Point(0.5, 0.5) };
            Grid.SetRow(_itemsHsb, 2);
            _itemsHsb.Scroll += ItemsHSB_Scroll;
            _controlGrid.Children.Add(_itemsHsb);

            RefreshOrientation();
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            this.Focus();
            e.Handled = true;
        }

        public void ScrollToHorizontalOffset(double value) => HorizontalScrollValue = value;

        private void ItemsHSB_Scroll(object sender, ScrollEventArgs e)
        {
            if (Orientation == Orientation.Vertical)
            {
                RefreshHScroll();
            }
            else
            {
                Refresh();
            }
        }

        public void ScrollToVerticalOffset(double value) => VerticalScrollValue = value;

        private void ItemsVSB_Scroll(object sender, ScrollEventArgs e)
        {
            if (Orientation == Orientation.Vertical)
            {
                Refresh();
            }
            else
            {
                RefreshHScroll();
            }
        }

        private void ItemsBorder_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            e.Handled = true;
            ScrollBar sb = Orientation == Orientation.Vertical ? _itemsVsb : _itemsHsb;
            double newVal = sb.Value + (_reverse ? e.Delta : 0 - e.Delta) / 120 * (_scrollViewCount * 0.3);
            if (newVal < 0)
            {
                newVal = 0;
            }

            if (newVal > sb.Maximum)
            {
                newVal = sb.Maximum;
            }

            sb.Value = newVal;
            Refresh();
        }

        private void BigList_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            Refresh();
        }

        internal virtual void Item_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            Refresh();
        }

        internal virtual void ItemCollectionManagerCollectionManagerChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            Refresh();
        }

        internal virtual void Child_MouseDown(object sender, MouseButtonEventArgs e)
        {

        }

        internal virtual void Child_MouseUp(object sender, MouseButtonEventArgs e)
        {

        }


        private void RefreshHScroll()
        {
            ScrollBar sb = Orientation == Orientation.Vertical ? _itemsHsb : _itemsVsb;
            _itemsPanel.Margin = Orientation == Orientation.Vertical ? new Thickness(0 - Math.Round(sb.Value), _panelOffset, 0, 0) : new Thickness(_panelOffset, 0 - Math.Round(sb.Value), 0, 0);

            if (_itemsPanel.Children.Count == 0)
            {
                return;
            }

            double width = Orientation == Orientation.Vertical ? _itemsPanel.ActualWidth : _itemsPanel.ActualHeight;
            double pwidth = Orientation == Orientation.Vertical ? _itemsBorder.ActualWidth : _itemsBorder.ActualHeight;
            double vwidth = Math.Abs(Orientation == Orientation.Vertical ? _itemsPanel.Margin.Left : _itemsPanel.Margin.Top) + pwidth;
            if (width > vwidth)
            {
                vwidth = width;
            }

            double unvwidth = vwidth - pwidth;
            if (unvwidth > 0 && sb.Track != null)
            {
                double ThumbH = pwidth / vwidth * sb.Track.ActualWidth;
                if (ThumbH < 0)
                {
                    ThumbH = 0;
                }

                sb.Maximum = unvwidth;
                sb.ViewportSize = ThumbH * (sb.Maximum - sb.Minimum) / (sb.Track.ActualWidth - ThumbH);
            }
            else
            {
                sb.ViewportSize = width;
                sb.Maximum = 0;
            }

            (Orientation == Orientation.Vertical ? HorizontalScroll : VerticalScroll)?.Invoke(this, new ScrollEventArgs(ScrollEventType.ThumbTrack, sb.Value));
        }

        internal void Refresh()
        {
            try
            {
                _refreshDelay.Enabled = false;
                _refreshDelay.Enabled = true;
            }
            catch
            {

            }
        }

        private void RefreshTimer_Elapsed(object sender, ElapsedEventArgs e)
        {
            RefreshInvoke(0);
        }

        private void RefreshInvoke(int typeLoad)
        {
            try
            {
                Dispatcher.InvokeAsync(() => RefreshMethod(typeLoad));
            }
            catch
            {

            }
        }

        private void RefreshMethod(int typeLoad)
        {
            //System.Diagnostics.Debug.WriteLine("RefreshMethod");
            //typeLoad == 0 по значению скрулла
            //typeLoad == 1 от верхнего элемента
            //typeLoad == 2 от нижнего элемента
            ScrollBar sb = Orientation == Orientation.Vertical ? _itemsVsb : _itemsHsb;
            _refreshSemaphore.Wait();
            {
                if (_itemsCollectionManager == null)
                {
                    _itemsPanel.Children.Clear();
                    _refreshSemaphore.Release();
                    return;
                }
                if (typeLoad == 0)
                {
                    double rv = sb.Value - _itemsCollectionManager.CheckIndex(_topItemIndex);
                    if (rv > 0)
                    {
                        int irv = (int)Math.Abs(rv);
                        _topItemIndex = _itemsCollectionManager.CheckIndex(_topItemIndex + irv);
                        _scrollOffset = rv - irv;
                    }
                    else
                    {
                        int irv = (int)Math.Ceiling(Math.Abs(rv));
                        _topItemIndex = _itemsCollectionManager.CheckIndex(_topItemIndex - irv);
                        _scrollOffset = rv + irv;
                    }
                }
                else if (typeLoad > 0)
                {
                    _scrollOffset = 0;
                }

                //Очистка панели
                for (int i = 0; i < _itemsPanel.Children.Count; i++)
                {
                    ((FrameworkElement)_itemsPanel.Children[i]).Visibility = Visibility.Collapsed;
                }

                UpdateLayoutItemsPanel();

                //Добавление элементов
                _viewCount = 0;
                double height = 0;
                double maxHeight = Orientation == Orientation.Vertical ? _itemsBorder.ActualHeight : _itemsBorder.ActualWidth;
                int CollectionCount = _itemsCollectionManager.Count;
                int index = _topItemIndex = _itemsCollectionManager.CheckIndex(_topItemIndex);
                int findex = _topItemIndex - 1;
                double sizeViewTopChild = 0;
                double sizeViewLastChild = 0;
                double sizeTopChild = 0;
                while (height < maxHeight && index < CollectionCount)
                {
                    FrameworkElement child = GetChild(_viewCount, index);
                    UpdateLayoutItemsPanel();
                    double CHeight = Orientation == Orientation.Vertical ? child.ActualHeight : child.ActualWidth;
                    height += CHeight;
                    _viewCount++;
                    index++;
                    if (_viewCount == 1)
                    {
                        sizeTopChild = CHeight;
                        sizeViewTopChild = (CHeight - CHeight * _scrollOffset) / CHeight;
                        _panelOffset = 0 - CHeight * _scrollOffset;
                        height += _panelOffset;
                        if (typeLoad == 2)
                        {
                            break;
                        }
                    }
                }

                //Заполнение оставшегося пространства
                if (height < maxHeight)
                {
                    if (findex >= 0)
                    {
                        height -= _panelOffset;
                        while (findex >= 0)
                        {
                            FrameworkElement child = GetChild(-1, findex);
                            UpdateLayoutItemsPanel();
                            double CHeight = Orientation == Orientation.Vertical ? child.ActualHeight : child.ActualWidth;
                            height += CHeight;
                            _topItemIndex = findex;
                            _viewCount++;
                            findex--;
                            if (height > maxHeight)
                            {
                                _scrollOffset = (height - maxHeight) / CHeight;
                                sizeViewTopChild = 1 - _scrollOffset;
                                _panelOffset = 0 - CHeight * _scrollOffset;
                                height += _panelOffset;
                                break;
                            }
                        }
                    }
                    else if (_panelOffset < 0)
                    {
                        if (sizeTopChild == 0 || (height - _panelOffset - maxHeight) / sizeTopChild < 0)
                        {
                            _scrollOffset = 0;
                            _panelOffset = 0;
                            sizeViewTopChild = 1;
                        }
                        else
                        {
                            height -= _panelOffset;
                            _scrollOffset = (height - maxHeight) / sizeTopChild;
                            sizeViewTopChild = 1 - _scrollOffset;
                            _panelOffset = 0 - sizeTopChild * _scrollOffset;
                            height += _panelOffset;
                        }
                    }
                }

                //Обновление вертикального скрулла
                sizeViewTopChild = Double.IsNaN(sizeViewTopChild) || Double.IsInfinity(sizeViewTopChild) ? 0 : sizeViewTopChild;
                _scrollViewCount = _viewCount;
                if (_panelOffset <= 0)
                {
                    _scrollViewCount--;
                }

                if (height > maxHeight)
                {
                    _scrollViewCount--;
                }

                if (GetLastChild() is FrameworkElement lastChild && (Orientation == Orientation.Vertical ? lastChild.ActualHeight : lastChild.ActualWidth) is double LHeight)
                {
                    sizeViewLastChild = height > maxHeight ? (LHeight - height + maxHeight) / LHeight : 0;
                }

                _scrollViewCount += sizeViewLastChild + sizeViewTopChild;
                if (_scrollViewCount < 0)
                {
                    _scrollViewCount = 0;
                }

                sb.Maximum = CollectionCount - _scrollViewCount;
                sb.Value = _topItemIndex + _scrollOffset;
                if (sb.Track != null && sb.Track.ActualHeight > 0)
                {
                    double ThumbH = _scrollViewCount / (double)CollectionCount * sb.Track.ActualHeight;
                    if (Double.IsNaN(ThumbH) || Double.IsInfinity(ThumbH))
                    {
                        ThumbH = 0;
                    }

                    if (sb.Track.ActualHeight - ThumbH == 0)
                    {
                        sb.ViewportSize = CollectionCount;
                    }
                    else
                    {
                        sb.ViewportSize = ThumbH * (sb.Maximum - sb.Minimum) / (sb.Track.ActualHeight - ThumbH);
                    }
                }

                //Смещение панели
                _panelOffset = _reverse ? -(height - maxHeight) : _panelOffset;
                _itemsPanel.Margin = Orientation == Orientation.Vertical ? new Thickness(0, _panelOffset, 0, 0) : new Thickness(_panelOffset, 0, 0, 0);

                //Обновление горизонтального скрулла
                RefreshHScroll();

                ViewRefreshed?.Invoke(this, new EventArgs());
                (Orientation == Orientation.Vertical ? VerticalScroll : HorizontalScroll)?.Invoke(this, new ScrollEventArgs(ScrollEventType.ThumbTrack, sb.Value));
            }
            _refreshSemaphore.Release();
        }

        internal virtual FrameworkElement GetChild(int indexChild, int indexSource)
        {
            //Создание элемента
            FrameworkElement itemControl = null;
            if (indexChild < 0)
            {
                if (!_reverse)
                {
                    if (_itemsPanel.Children.Count > 0 && _itemsPanel.Children[_itemsPanel.Children.Count - 1].Visibility == Visibility.Collapsed)
                    {
                        itemControl = _itemsPanel.Children[_itemsPanel.Children.Count - 1] as FrameworkElement;
                        itemControl.Visibility = Visibility.Visible;
                        _itemsPanel.Children.RemoveAt(_itemsPanel.Children.Count - 1);
                        _itemsPanel.Children.Insert(0, itemControl);
                    }
                    else
                    {
                        itemControl = CreateChild();
                        _itemsPanel.Children.Insert(0, itemControl);
                    }
                }
                else
                {
                    if (_itemsPanel.Children.Count > 0 && _itemsPanel.Children[0].Visibility == Visibility.Collapsed)
                    {
                        itemControl = _itemsPanel.Children[0] as FrameworkElement;
                        itemControl.Visibility = Visibility.Visible;
                        _itemsPanel.Children.RemoveAt(0);
                        _itemsPanel.Children.Add(itemControl);
                    }
                    else
                    {
                        itemControl = CreateChild();
                        _itemsPanel.Children.Add(itemControl);
                    }
                }
            }
            else if (indexChild >= 0 && indexChild < _itemsPanel.Children.Count)
            {
                indexChild = _reverse ? _itemsPanel.Children.Count - 1 - indexChild : indexChild;
                itemControl = _itemsPanel.Children[indexChild] as FrameworkElement;
                itemControl.Visibility = Visibility.Visible;
            }
            else
            {
                itemControl = CreateChild();
                if (_reverse)
                {
                    _itemsPanel.Children.Insert(0, itemControl);
                }
                else
                {
                    _itemsPanel.Children.Add(itemControl);
                }
            }
            itemControl.UpdateLayout();

            //Задание контекста данных для представления контента
            if (itemControl is FrameworkElement presenther && _itemsCollectionManager.GetItem(indexSource) is object item && presenther.DataContext != item)
            {
                if (presenther.DataContext is INotifyPropertyChanged oldChanged)
                {
                    oldChanged.PropertyChanged -= Item_PropertyChanged;
                }

                if (item is INotifyPropertyChanged newChanged)
                {
                    newChanged.PropertyChanged += Item_PropertyChanged;
                }

                presenther.DataContext = item;
            }

            return itemControl;
        }

        private FrameworkElement CreateChild()
        {
            FrameworkElement child = null;
            if (_itemTemplate != null)
            {
                child = ItemTemplate.LoadContent() as FrameworkElement;
            }

            if (child == null)
            {
                child = new DefaultItem();
            }

            child.MouseDown += Child_MouseDown;
            child.MouseUp += Child_MouseUp;
            return child;
        }

        private UIElement GetLastChild() => _reverse ? First(_itemsPanel.Children, x => x.Visibility == Visibility.Visible) : Last(_itemsPanel.Children, x => x.Visibility == Visibility.Visible);

        private UIElement Last(UIElementCollection c, Func<UIElement, bool> action)
        {
            for (int i = c.Count - 1; i >= 0; i--)
            {
                if (action(c[i]))
                {
                    return c[i];
                }
            }

            return null;
        }

        private UIElement First(UIElementCollection c, Func<UIElement, bool> action)
        {
            for (int i = 0; i < c.Count; i++)
            {
                if (action(c[i]))
                {
                    return c[i];
                }
            }

            return null;
        }

        private void ClearChild()
        {
            for (int i = 0; i < _itemsPanel.Children.Count; i++)
            {
                if (_itemsPanel.Children[i] is FrameworkElement itemControl)
                {
                    itemControl.MouseDown -= Child_MouseDown;
                    itemControl.MouseUp -= Child_MouseUp;
                    if (itemControl.DataContext is INotifyPropertyChanged viewChanged)
                    {
                        viewChanged.PropertyChanged -= Item_PropertyChanged;
                    }

                    itemControl.DataContext = null;
                    if (itemControl is FrameworkElement presenther)
                    {
                        if (presenther.DataContext is INotifyPropertyChanged presentherChanged)
                        {
                            presentherChanged.PropertyChanged -= Item_PropertyChanged;
                        }

                        presenther.DataContext = null;
                    }
                    itemControl.ContextMenu = null;
                }
            }

            _itemsPanel.Children.Clear();
            Refresh();
        }

        private void UpdateLayoutItemsPanel()
        {
            Size size = new Size(_itemsBorder.ActualWidth, _itemsBorder.ActualHeight);
            _itemsBorder.Measure(size);
            //ItemsBorder.Arrange(new Rect(size));
            _itemsBorder.UpdateLayout();
        }
    }
}
