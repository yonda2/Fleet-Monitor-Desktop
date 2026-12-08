using System;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace FleetMonitor {
 public static class SingleClickEditingTests {
  private static int checks;
  private static void Check(bool ok,string name){if(!ok)throw new Exception("FAILED interaction check: "+name);checks++;}
  private static T Descendant<T>(DependencyObject root) where T:DependencyObject {
   if(root is T)return (T)root;
   for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){var result=Descendant<T>(VisualTreeHelper.GetChild(root,i));if(result!=null)return result;}return null;
  }
  private static DataGridCell Cell(DataGrid grid,int row,int column) {
   var container=(DataGridRow)grid.ItemContainerGenerator.ContainerFromIndex(row);
   var presenter=Descendant<System.Windows.Controls.Primitives.DataGridCellsPresenter>(container);
   return (DataGridCell)presenter.ItemContainerGenerator.ContainerFromIndex(column);
  }
  private static void Pump() {var frame=new DispatcherFrame();var timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(250)};timer.Tick+=(s,e)=>{timer.Stop();frame.Continue=false;};timer.Start();Dispatcher.PushFrame(frame);}
  private static MouseButtonEventArgs Click(DataGrid grid,DependencyObject source) {
   var click=new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=UIElement.PreviewMouseLeftButtonDownEvent,Source=source};grid.RaiseEvent(click);return click;
  }
  public static int Run() {
   checks=0;Application app=null;if(Application.Current==null)app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   var row=new VesselRow(new Snapshot{Name="Interaction fixture"});row.Data.Services["VSAT"]="Unknown";row.Data.Services["OneWeb"]="Unknown";
   var grid=new DataGrid{AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false,SelectionUnit=DataGridSelectionUnit.Cell,ItemsSource=new ObservableCollection<VesselRow>{row}};
   foreach(string service in new[]{"VSAT","OneWeb"})grid.Columns.Add(new DataGridComboBoxColumn{Header=service,Width=150,ItemsSource=Logic.Statuses,SelectedItemBinding=new Binding("["+service+"]"){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged}});
   grid.Columns.Add(new DataGridTextColumn{Header="Location",Width=180,Binding=new Binding("Location"){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged}});
   grid.Columns.Add(new DataGridTextColumn{Header="Name",IsReadOnly=true,Binding=new Binding("Name")});
   SingleClickEditing.Attach(grid);
   var window=new Window{Title="Fleet Monitor interaction checks",Left=-10000,Top=-10000,Width=700,Height=250,ShowInTaskbar=false,ShowActivated=false,Content=grid};
   try {
    window.Show();window.UpdateLayout();Pump();
    var first=Cell(grid,0,0);Click(grid,first);Pump();
    var combo=Descendant<ComboBox>(first);Check(first.IsEditing&&combo!=null&&combo.IsDropDownOpen,"first click opens dropdown from an unfocused cell");
    combo.SelectedItem="Offline";combo.IsDropDownOpen=false;Pump();Check(row["VSAT"]=="Offline"&&!first.IsEditing,"dropdown choice commits model and ends cell edit; value="+row["VSAT"]+"; editing="+first.IsEditing);
    var second=Cell(grid,0,1);Click(grid,second);Pump();var other=Descendant<ComboBox>(second);Check(second.IsEditing&&other!=null&&other.IsDropDownOpen,"single click opens neighboring dropdown");
    other.SelectedItem="Online";other.IsDropDownOpen=false;
    var location=Cell(grid,0,2);Click(grid,location);Pump();var text=Descendant<TextBox>(location);
    Check(location.IsEditing&&text!=null,"switching from dropdown opens text input without deferred commit closing it");
    text.Text="UI interaction fixture";Pump();Check(row.Location=="UI interaction fixture","text input updates model immediately");
    var same=Click(grid,text);Pump();Check(!same.Handled&&location.IsEditing,"click inside active text input keeps native caret behavior");
    Click(grid,first);Pump();combo=Descendant<ComboBox>(first);Check(first.IsEditing&&combo!=null&&combo.IsDropDownOpen&&row.Location=="UI interaction fixture","text-to-dropdown switch commits text and opens list in one click");
    combo.IsDropDownOpen=false;Pump();
    var name=Cell(grid,0,3);var readOnly=Click(grid,name);Pump();Check(!readOnly.Handled&&!name.IsEditing,"computed or read-only column cannot be edited");
    grid.IsReadOnly=true;var saved=Click(grid,first);Pump();Check(!saved.Handled&&!first.IsEditing,"saved report stays read only until editing is enabled");
    return checks;
   }finally{window.Close();if(app!=null)app.Shutdown();}
  }
 }
}
