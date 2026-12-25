using System.IO;
using System.Windows;
using System.Windows.Controls;
using IRLMMO.Authoring;

namespace IRLMMO.GameEditor;

internal partial class SeasonWorkspace
{
    bool editedQuests;
    List<FestivalQuest> festivalRows=[];
    internal void OpenFestivalQuests(){
        if(doc.Id=="frostlight")Tabs.SelectedItem=QuestTab;
        else Status.Text="Open Frostlight, then choose Festival quests.";
    }
    void ShowFestivalQuests(){
        CadenceColumn.ItemsSource=new[]{"Daily","Weekly"};
        ActionColumn.ItemsSource=FestivalQuest.Actions;
        festivalRows=(doc.FestivalQuests??FestivalQuest.Defaults()).ToList();
        QuestGrid.ItemsSource=festivalRows;
        editedQuests=false;
    }
    void CollectFestivalQuests(){
        if(doc.Id!="frostlight")return;
        if(!QuestGrid.CommitEdit(DataGridEditingUnit.Cell,true)||!QuestGrid.CommitEdit(DataGridEditingUnit.Row,true))
            throw new InvalidDataException("Finish the quest edit and check the numbers.");
        if(editedQuests){
            doc.FestivalQuests=festivalRows.ToArray();
            SeasonalQuests.Prepare(doc,snapshot(),true);
            ShowNonMapLinks();
        }
    }
    void QuestEdit(object sender,DataGridCellEditEndingEventArgs e){
        if(e.EditAction==DataGridEditAction.Commit)dirty=editedQuests=true;
    }
    void ChangeRows(Action change)=>Try(()=>{
        CollectFestivalQuests();
        change();
        dirty=editedQuests=true;
        QuestGrid.Items.Refresh();
    });
    void AddFestivalQuest(object sender,RoutedEventArgs e)=>ChangeRows(()=>{
        if(festivalRows.Count>=12)throw new InvalidDataException("Maximum 12 festival quests.");
        var row=new FestivalQuest{Id="quest_"+Guid.NewGuid().ToString("N")[..6],Name="New quest",
            Activity=FestivalQuest.Actions.Keys.FirstOrDefault(k=>!festivalRows.Any(r=>r.Cadence=="Daily"&&r.Activity==k))??"tree"};
        festivalRows.Add(row);QuestGrid.SelectedItem=row;
    });
    void RemoveFestivalQuest(object sender,RoutedEventArgs e){
        if(QuestGrid.SelectedItem is FestivalQuest row)ChangeRows(()=>festivalRows.Remove(row));
    }
    void ResetFestivalQuests(object sender,RoutedEventArgs e){
        if(MessageBox.Show("Replace this draft’s quest list with the six defaults?","Festival quests",MessageBoxButton.YesNo)==MessageBoxResult.Yes)
            ChangeRows(()=>{festivalRows.Clear();festivalRows.AddRange(FestivalQuest.Defaults());});
    }
}
