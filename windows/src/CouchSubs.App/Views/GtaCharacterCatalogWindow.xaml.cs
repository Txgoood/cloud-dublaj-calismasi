// SPDX-License-Identifier: AGPL-3.0-only
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using CouchSubs.Core.Dubbing;

namespace CouchSubs.App.Views;

public partial class GtaCharacterCatalogWindow : Window
{
    private readonly GtaCharacterCatalog catalog = GtaCharacterCatalog.Embedded;

    public GtaCharacterCatalogWindow()
    {
        InitializeComponent();
        CreditsLink.Tag = catalog.CreditsUrl;
        DialogueLink.Tag = catalog.DialogueUrl;
        RefreshList();
    }

    private void OnSearch(object sender, TextChangedEventArgs e)
    {
        if (Characters is not null) RefreshList();
    }

    private void RefreshList()
    {
        var query = Search.Text.Trim();
        var results = catalog.Characters.Where(character => query.Length == 0 || character.Matches(query)).ToArray();
        ResultCount.Text = $"{results.Length} / {catalog.Characters.Count} kayıt";
        Characters.ItemsSource = results;
        Characters.SelectedIndex = results.Length == 0 ? -1 : 0;
    }

    private void OnSelected(object sender, SelectionChangedEventArgs e)
    {
        var character = Characters.SelectedItem as GtaCharacter;
        CharacterName.Text = character?.Name ?? "Karakter bulunamadı";
        Performer.Text = character is null ? "" : "Oyuncu · " + string.Join(", ", character.Performers);
        Aliases.Text = character?.Aliases is { Count: > 0 } aliases ? "Diğer adlar · " + string.Join(", ", aliases) : "";
        Note.Text = character?.Note ?? "";
        SetLink(ProfileLink, character?.ProfileUrl);
        SetLink(SceneLink, character?.SceneUrl);
    }

    private static void SetLink(Button button, Uri? link)
    {
        button.Tag = link;
        button.Visibility = link is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnOpenLink(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: Uri { IsAbsoluteUri: true, Scheme: "https" } link }) return;
        try { Process.Start(new ProcessStartInfo(link.AbsoluteUri) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(this, "Bağlantı tarayıcıda açılamadı.", Title);
        }
    }
}
