using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private ItemWorkspaceView? itemWorkspace;
    private Item? itemEdit;
    private string? previousItemId;
    private Action<Item>? afterNewItemSave;
    private bool restoringNavigation;
    private TabControl? activeItemTabs;

    private void ResetItemWorkspace()
    {
        itemWorkspace = null;
        activeItemTabs = null;
        itemEdit = null;
        previousItemId = null;
        afterNewItemSave = null;
    }

    private void OpenItemWorkspace(string? requestedId)
    {
        if (itemWorkspace is null)
        {
            itemWorkspace = new ItemWorkspaceView(working.Items, key => GetIconCatalogue()?.Find(key)?.Thumbnail);
            itemWorkspace.ItemSelected += item => OpenCatalogueItem(item, false);
            itemWorkspace.SaveRequested += () => SaveCurrentItem();
            itemWorkspace.RevertRequested += RevertCurrentItem;
            itemWorkspace.NewRequested += () => BeginNewItem("New item");
        }

        if (requestedId is not null && working.Items.FirstOrDefault(item => item.Id == requestedId) is { } requested)
        {
            if (itemEdit?.Id == requestedId && !ReferenceEquals(EditorHost.Content, itemWorkspace))
                RenderItemCard();
            OpenCatalogueItem(requested, true);
        }
        else if (itemEdit is null && working.Items.FirstOrDefault() is { } first)
            OpenCatalogueItem(first, false);
        else
            RenderItemCard();

        EditorHost.Content = itemWorkspace;
    }

    private void OpenCatalogueItem(Item item, bool reveal)
    {
        if (itemEdit?.Id != item.Id)
        {
            if (!ResolveItemEdit())
            {
                itemWorkspace?.SelectItem(itemEdit?.Id);
                return;
            }

            // Resolving the previous edit can refresh the catalogue. Use the current record.
            var savedItem = working.Items.FirstOrDefault(candidate => candidate.Id == item.Id);
            if (savedItem is null)
                return;
            itemEdit = ContentFiles.CopyItem(savedItem);
            previousItemId = null;
            afterNewItemSave = null;
            RenderItemCard();
        }

        itemWorkspace?.SelectItem(item.Id, reveal);
    }

    private void BeginNewItem(string name, Action<Item>? onSave = null)
    {
        if (!ResolveItemEdit())
            return;

        previousItemId = itemEdit?.Id;
        afterNewItemSave = onSave;
        itemEdit = new Item { Id = NewId("item"), Name = name };
        itemWorkspace?.SelectItem(null);
        RenderItemCard();
    }

    private void NewItemForShop(Npc npc)
    {
        Navigation.SelectedIndex = ItemSection;
        returnNpcId = npc.Id;
        returnTab = "Shop";
        BackToNpcButton.Visibility = Visibility.Visible;
        BeginNewItem("New shop item", item =>
        {
            var offer = Add(npc.Shop, new ShopOffer { Id = NewId("offer"), ItemId = item.Id });
            selectedOffers[npc.Id] = offer.Id;
        });
    }

    private Item? CurrentCommittedItem() => itemEdit is null ? null :
        working.Items.FirstOrDefault(item => item.Id == itemEdit.Id);

    private bool HasPendingItemEdit()
    {
        if (itemEdit is null)
            return false;

        return CurrentCommittedItem() is not { } stored || !ContentFiles.ItemsMatch(stored, itemEdit) ||
               (itemWorkspace?.IsVisible == true &&
                Descendants(itemWorkspace).OfType<FrameworkElement>().Any(Validation.GetHasError));
    }

    private bool ResolveItemEdit()
    {
        if (!HasPendingItemEdit())
            return true;

        var decision = MessageBox.Show(this, $"Save changes to {itemEdit!.Name}?", "Unsaved item",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        switch (decision)
        {
            case MessageBoxResult.Yes:
                return SaveCurrentItem();
            case MessageBoxResult.No:
                RevertCurrentItem();
                return true;
            default:
                return false;
        }
    }

    private bool SaveCurrentItem()
    {
        if (itemEdit is not { } edit)
            return true;
        if (!CommitEdits())
            return false;

        var issues = ContentFiles.ValidateItem(edit).ToArray();
        if (issues.Length > 0)
        {
            itemWorkspace?.SetStatus("Correct this item's fields before saving.");
            ShowText("Fix these item fields", string.Join(Environment.NewLine, issues));
            return false;
        }

        var stored = CurrentCommittedItem();
        if (stored is not null && ContentFiles.ItemsMatch(stored, edit))
        {
            itemWorkspace?.SetStatus("This item is already saved in the working draft.");
            return true;
        }

        var committed = ContentFiles.CopyItem(edit);
        if (stored is null)
            working.Items.Add(committed);
        else
            working.Items[working.Items.IndexOf(stored)] = committed;

        var onSave = afterNewItemSave;
        previousItemId = null;
        afterNewItemSave = null;
        onSave?.Invoke(committed);

        itemWorkspace?.Reload(committed.Id);
        itemWorkspace?.SetStatus("Saved to the working draft.");
        Status.Text = $"Item saved · {committed.Name}";
        return true;
    }

    private void RevertCurrentItem()
    {
        if (itemEdit is null)
            return;

        var stored = CurrentCommittedItem();
        var wasNew = stored is null;
        var currentTab = activeItemTabs?.SelectedIndex ?? 0;
        stored ??= working.Items.FirstOrDefault(item => item.Id == previousItemId) ?? working.Items.FirstOrDefault();
        itemEdit = stored is null ? null : ContentFiles.CopyItem(stored);
        previousItemId = null;
        afterNewItemSave = null;

        RenderItemCard(wasNew ? 0 : currentTab);
        itemWorkspace?.SelectItem(stored?.Id);
        var message = wasNew ? "New item discarded." : "Item reverted to its last saved values.";
        itemWorkspace?.SetStatus(message);
        Status.Text = message;
    }

    private void RenderItemCard(int tabIndex = 0)
    {
        if (itemWorkspace is null)
            return;

        RecordName.ClearValue(TextBlock.TextProperty);
        if (itemEdit is not { } edit)
        {
            RecordName.Text = "Items & Equipment";
            RecordId.Text = "";
            activeItemTabs = null;
            itemWorkspace.SetCard(Page(Hint("Choose an item from the catalogue or create a new one.")),
                false, "");
            return;
        }

        RecordName.SetBinding(TextBlock.TextProperty, new Binding(nameof(ContentRecord.Name)) { Source = edit });
        RecordId.Text = edit.Id;
        var editor = ItemEditor(edit);
        MarkRecord(editor, edit);
        activeItemTabs = editor;
        editor.SelectedIndex = Math.Clamp(tabIndex, 0, editor.Items.Count - 1);
        editor.AddHandler(Binding.SourceUpdatedEvent, new EventHandler<DataTransferEventArgs>((_, _) => RefreshItemStatus()));
        editor.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler((_, _) => RefreshItemStatus()));
        itemWorkspace.SetCard(editor, true, "");
        RefreshItemStatus();
    }

    private void RefreshItemStatus()
    {
        if (itemEdit is null)
            return;
        var status = CurrentCommittedItem() is null ? "New item · Save to add it to the catalogue." :
            HasPendingItemEdit() ? "Unsaved item changes." : "Saved item.";
        itemWorkspace?.SetStatus(status);
    }
}
