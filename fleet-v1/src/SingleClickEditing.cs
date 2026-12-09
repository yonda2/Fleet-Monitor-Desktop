using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace FleetMonitor {
 public static class SingleClickEditing {
  public static void Attach(DataGrid grid) {
   grid.PreviewMouseLeftButtonDown+=(s,e)=>BeginFromPointer(grid,e);
   grid.PreparingCellForEdit+=(s,e)=>PrepareEditor(grid,e);
  }
  private static DependencyObject Parent(DependencyObject item) {
   if(item is Visual || item is Visual3D){var visualParent=VisualTreeHelper.GetParent(item);if(visualParent!=null)return visualParent;}
   var element=item as FrameworkElement;if(element!=null)return element.Parent??element.TemplatedParent;
   var content=item as FrameworkContentElement;
   return content!=null?content.Parent:LogicalTreeHelper.GetParent(item);
  }
  private static T Ancestor<T>(DependencyObject item) where T:DependencyObject {
   for(var current=item;current!=null;current=Parent(current))if(current is T)return (T)current;
   return null;
  }
  private static T Child<T>(DependencyObject item) where T:DependencyObject {
   if(item is T)return (T)item;
   for(int i=0;i<VisualTreeHelper.GetChildrenCount(item);i++){var found=Child<T>(VisualTreeHelper.GetChild(item,i));if(found!=null)return found;}
   return null;
  }
  private static bool IsCurrent(DataGrid grid,DataGridCell cell) {
   return cell.IsEditing && ReferenceEquals(grid.CurrentCell.Item,cell.DataContext) && grid.CurrentCell.Column==cell.Column;
  }
  private static void BeginFromPointer(DataGrid grid,MouseButtonEventArgs e) {
   if(e.ChangedButton!=MouseButton.Left || grid.IsReadOnly)return;
   var cell=Ancestor<DataGridCell>(e.OriginalSource as DependencyObject);
   if(cell==null || Ancestor<DataGrid>(cell)!=grid || cell.IsReadOnly || cell.IsEditing || !cell.IsEnabled)return;
   var edits=grid.Items as System.ComponentModel.IEditableCollectionView;
   if(edits!=null && edits.IsEditingItem && !grid.CommitEdit(DataGridEditingUnit.Row,true))return;
   grid.CurrentCell=new DataGridCellInfo(cell);cell.IsSelected=true;cell.Focus();
   if(grid.BeginEdit(e))e.Handled=true;
  }
  private static void PrepareEditor(DataGrid grid,DataGridPreparingCellForEditEventArgs e) {
   var pointer=e.EditingEventArgs as MouseButtonEventArgs;if(pointer==null)return;
   var cell=Ancestor<DataGridCell>(e.EditingElement);if(cell==null)return;
   var combo=Child<ComboBox>(e.EditingElement);
   var text=Child<TextBox>(e.EditingElement);
   grid.Dispatcher.BeginInvoke(new Action(()=>{
    if(!IsCurrent(grid,cell))return;
    if(combo!=null) {
     KeyEventHandler cancelEdit=(sender,key)=>{if(key.Key==Key.Escape&&IsCurrent(grid,cell)){grid.CancelEdit(DataGridEditingUnit.Cell);grid.CancelEdit(DataGridEditingUnit.Row);key.Handled=true;}};
     EventHandler closed=null;closed=(sender,args)=>{
      combo.DropDownClosed-=closed;combo.PreviewKeyDown-=cancelEdit;
      grid.Dispatcher.BeginInvoke(new Action(()=>{if(IsCurrent(grid,cell)){grid.CommitEdit(DataGridEditingUnit.Cell,true);grid.CommitEdit(DataGridEditingUnit.Row,true);cell.Focus();}}),DispatcherPriority.Background);
     };
     combo.PreviewKeyDown+=cancelEdit;combo.DropDownClosed+=closed;combo.Focus();combo.IsDropDownOpen=true;
    } else if(text!=null) {
     text.Focus();int position=text.GetCharacterIndexFromPoint(pointer.GetPosition(text),true);
     text.Select(position<0?text.Text.Length:position,0);
    }
   }),DispatcherPriority.Input);
  }
 }
}
