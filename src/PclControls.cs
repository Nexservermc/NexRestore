using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace NexRestore {
 /// <summary>
 /// 对应 PCL 的 Controls/MyButton.xaml + MyButton.xaml.vb：
 /// 控件本身负责配色状态与按压动画，视觉骨架放在 XAML ControlTemplate 里。
 /// 这里继承 Button，保证原有 RoutedEventHandler 与 IsEnabled 用法不变。
 /// </summary>
 public class MyButton : Button {
  public enum ColorState { Normal, Highlight, Danger }

  public static readonly DependencyProperty ColorTypeProperty = DependencyProperty.Register(
   "ColorType", typeof(ColorState), typeof(MyButton), new PropertyMetadata(ColorState.Normal));

  public ColorState ColorType {
   get { return (ColorState)GetValue(ColorTypeProperty); }
   set { SetValue(ColorTypeProperty, value); }
  }

  bool mouseDown;
  ScaleTransform foreScale;

  public override void OnApplyTemplate() {
   base.OnApplyTemplate();
   foreScale = Template == null ? null : Template.FindName("ForeScale", this) as ScaleTransform;
  }

  protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) {
   mouseDown = true;
   Focus();
   // 按下先弹到 0.90，再过冲回 1，整段带一点回弹。
   Anim.Spring(foreScale, 0.95, 1, 340);
   base.OnMouseLeftButtonDown(e);
  }

  protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) {
   if (mouseDown) {
    mouseDown = false;
    // 抬手时过冲到 1.07 再落回，弹性比 PCL 原版更明显。
    Anim.Spring(foreScale, 1.03, 1, 420);
   }
   base.OnMouseLeftButtonUp(e);
  }

  protected override void OnMouseLeave(MouseEventArgs e) {
   if (mouseDown) {
    mouseDown = false;
    // 按住后拖出再松手，也算一次点击完成，回弹照常。
    Anim.Spring(foreScale, 1.03, 1, 420);
   } else {
    // 单纯悬停 / 移出不弹，只做平滑复位。
    Anim.ScaleTo(foreScale, 1, Tokens.Motion.Normal);
   }
   base.OnMouseLeave(e);
  }
 }

 /// <summary>
 /// 对应 PCL 的 Controls/MyCard.vb：自定义 Border，标题 / 圆角 / 内容都由控件自己管理，
 /// 样式只引用语义资源键。继承 Border 是为了兼容调用方已有的 Border 用法。
 /// </summary>
 public class MyCard : Border {
  public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
   "Title", typeof(string), typeof(MyCard), new PropertyMetadata("", OnTitleChanged));

  public string Title {
   get { return (string)GetValue(TitleProperty); }
   set { SetValue(TitleProperty, value); }
  }

  TextBlock header;

  static void OnTitleChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) {
   var card = sender as MyCard;
   if (card != null && card.header != null) Ui.SetText(card.header, e.NewValue as string ?? "");
  }

  public MyCard(string title, UIElement content, bool fill) {
   var grid = new Grid();
   grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Tokens.Size.CardHead) });
   grid.RowDefinitions.Add(new RowDefinition { Height = fill ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });

   header = new TextBlock {
    Text = title ?? "",
    FontSize = Tokens.Type.Body,
    FontWeight = FontWeights.Bold,
    VerticalAlignment = VerticalAlignment.Center,
    Margin = new Thickness(15, 0, 15, 0)
   };
   Ui.Ref(header, TextBlock.ForegroundProperty, Keys.Text);
   grid.Children.Add(header);

   var body = new ContentControl {
    Content = content,
    Margin = new Thickness(15, 0, 15, 15),
    HorizontalContentAlignment = HorizontalAlignment.Stretch,
    VerticalContentAlignment = fill ? VerticalAlignment.Stretch : VerticalAlignment.Top
   };
   Grid.SetRow(body, 1);
   grid.Children.Add(body);

   CornerRadius = Tokens.R(Tokens.Radius.Lg);
   BorderThickness = new Thickness(1);
   Child = grid;
   Effect = Ui.CardShadow;
   SnapsToDevicePixels = true;
   Ui.Ref(this, BackgroundProperty, Keys.Surface);
   Ui.Ref(this, BorderBrushProperty, Keys.Border);
  }
 }
}
