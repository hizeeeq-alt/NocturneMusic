using Microsoft.Maui.Controls;
using Microsoft.Maui.Storage;
using System.Collections.ObjectModel;
using System.Net.Http;
using System.Text.Json;

#if ANDROID
using Android.Media;
#endif

namespace NocturneMusic;

public sealed class MainPage : ContentPage
{
    const string AudiusApi = "https://discoveryprovider.audius.co/v1";
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };

    readonly ObservableCollection<Track> tracks = new();
    readonly ObservableCollection<OnlineTrack> searchResults = new();
    readonly CollectionView list;
    readonly CollectionView onlineList;
    readonly Label nowPlaying;
    readonly Entry searchEntry;
    readonly Label searchStatus;
#if ANDROID
    MediaPlayer? player;
#endif

    public MainPage()
    {
        Title = "Nocturne";
        BackgroundColor = Color.FromArgb("#090A10");

        var title = new Label { Text = "NOCTURNE", FontSize = 28, CharacterSpacing = 5, FontAttributes = FontAttributes.Bold, TextColor = Colors.White };
        var subtitle = new Label { Text = "YOUR MUSIC. YOUR NIGHT.", FontSize = 10, CharacterSpacing = 3, TextColor = Color.FromArgb("#9295A7") };
        nowPlaying = new Label { Text = "Ничего не играет", FontSize = 14, TextColor = Color.FromArgb("#D8D9E2") };

        var add = MakeButton("＋  Добавить музыку", "#7667F5");
        add.Clicked += async (_, _) => await AddTrack();
        var play = MakeButton("▶  Воспроизвести", "#252637");
        play.Clicked += (_, _) => PlaySelected();
        var stop = MakeButton("■  Стоп", "#252637");
        stop.Clicked += (_, _) => Stop();
        var controls = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 10 };
        controls.Add(play, 0); controls.Add(stop, 1);

        list = new CollectionView { ItemsSource = tracks, SelectionMode = SelectionMode.Single, EmptyView = new Label { Text = "Твоя библиотека пока пуста", TextColor = Color.FromArgb("#77798B"), HorizontalTextAlignment = TextAlignment.Center, Margin = 20 } };
        list.ItemTemplate = new DataTemplate(() =>
        {
            var name = new Label { TextColor = Colors.White, FontSize = 15, VerticalOptions = LayoutOptions.Center };
            name.SetBinding(Label.TextProperty, nameof(Track.Name));
            var sub = new Label { Text = "ЛОКАЛЬНЫЙ ФАЙЛ", TextColor = Color.FromArgb("#888A9C"), FontSize = 9, CharacterSpacing = 1 };
            var stack = new VerticalStackLayout { Spacing = 3, Children = { name, sub }, Padding = new Thickness(12, 10) };
            return new Border { Stroke = Color.FromArgb("#292A3A"), StrokeThickness = 1, BackgroundColor = Color.FromArgb("#151621"), StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 }, Content = stack, Margin = new Thickness(0, 4) };
        });
        list.SelectionChanged += (_, e) =>
        {
            if (e.CurrentSelection.FirstOrDefault() is Track t) { PlayFile(t); list.SelectedItem = null; }
        };

        searchEntry = new Entry
        {
            Placeholder = "Название песни или исполнитель…",
            TextColor = Colors.White,
            PlaceholderColor = Color.FromArgb("#77798B"),
            BackgroundColor = Color.FromArgb("#171824"),
            ReturnType = ReturnType.Search,
            ClearButtonVisibility = ClearButtonVisibility.WhileEditing
        };
        searchEntry.Completed += async (_, _) => await SearchMusic();
        var searchButton = MakeButton("⌕  Найти музыку", "#7667F5");
        searchButton.Clicked += async (_, _) => await SearchMusic();
        searchStatus = new Label { Text = "Поиск по каталогу Audius", FontSize = 11, TextColor = Color.FromArgb("#888A9C") };

        onlineList = new CollectionView
        {
            ItemsSource = searchResults,
            SelectionMode = SelectionMode.None,
            EmptyView = new Label { Text = "Введи название песни или исполнителя", TextColor = Color.FromArgb("#77798B"), HorizontalTextAlignment = TextAlignment.Center, Margin = 18 }
        };
        onlineList.ItemTemplate = new DataTemplate(() =>
        {
            var name = new Label { TextColor = Colors.White, FontSize = 14, FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.TailTruncation };
            name.SetBinding(Label.TextProperty, nameof(OnlineTrack.Title));
            var artist = new Label { TextColor = Color.FromArgb("#9295A7"), FontSize = 11, LineBreakMode = LineBreakMode.TailTruncation };
            artist.SetBinding(Label.TextProperty, nameof(OnlineTrack.Artist));
            var textStack = new VerticalStackLayout { Spacing = 3, Children = { name, artist }, VerticalOptions = LayoutOptions.Center };
            var playOnline = new Button { Text = "▶", TextColor = Colors.White, BackgroundColor = Color.FromArgb("#7667F5"), CornerRadius = 10, WidthRequest = 46, HeightRequest = 42, Padding = 0 };
            playOnline.Clicked += (_, e) => { if ((senderTrack(e) is OnlineTrack t)) PlayOnline(t); };
            var download = new Button { Text = "↓", TextColor = Colors.White, BackgroundColor = Color.FromArgb("#252637"), CornerRadius = 10, WidthRequest = 46, HeightRequest = 42, Padding = 0 };
            download.Clicked += async (_, e) => { if (senderTrack(e) is OnlineTrack t) await DownloadTrack(t); };
            var buttons = new HorizontalStackLayout { Spacing = 6, Children = { playOnline, download } };
            var grid = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 8, Padding = new Thickness(10, 8) };
            grid.Add(textStack, 0); grid.Add(buttons, 1);
            return new Border { Stroke = Color.FromArgb("#292A3A"), StrokeThickness = 1, BackgroundColor = Color.FromArgb("#151621"), StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 }, Content = grid, Margin = new Thickness(0, 4) };
        });

        Content = new ScrollView { Content = new VerticalStackLayout
        {
            Padding = new Thickness(22, 28), Spacing = 16,
            Children =
            {
                new VerticalStackLayout { Spacing = 3, Children = { title, subtitle } },
                new Border { Stroke = Color.FromArgb("#343047"), StrokeThickness = 1, BackgroundColor = Color.FromArgb("#171622"), StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 18 }, Padding = 16, Content = new VerticalStackLayout { Spacing = 12, Children = { new Label { Text = "СЕЙЧАС ИГРАЕТ", FontSize = 10, CharacterSpacing = 2, TextColor = Color.FromArgb("#9B91FF") }, nowPlaying, controls } } },
                add,
                new Label { Text = "ПОИСК МУЗЫКИ", FontSize = 11, CharacterSpacing = 2, TextColor = Color.FromArgb("#9B91FF"), Margin = new Thickness(0, 8, 0, 0) },
                searchEntry, searchButton, searchStatus,
                new Border { Stroke = Color.FromArgb("#292A3A"), StrokeThickness = 1, BackgroundColor = Color.FromArgb("#10111A"), StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 }, Padding = 8, Content = onlineList, HeightRequest = 360 },
                new Label { Text = "МОЯ МУЗЫКА", FontSize = 11, CharacterSpacing = 2, TextColor = Color.FromArgb("#9B91FF"), Margin = new Thickness(0, 8, 0, 0) },
                new Border { Stroke = Color.FromArgb("#292A3A"), StrokeThickness = 1, BackgroundColor = Color.FromArgb("#10111A"), StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 }, Padding = 8, Content = list, HeightRequest = 260 }
            }
        }};
        LoadLibrary();
    }

    static OnlineTrack? senderTrack(EventArgs e) => (e as Button)?.BindingContext as OnlineTrack;

    Button MakeButton(string text, string color) => new() { Text = text, TextColor = Colors.White, BackgroundColor = Color.FromArgb(color), CornerRadius = 12, HeightRequest = 48, FontAttributes = FontAttributes.Bold };

    async Task SearchMusic()
    {
        var query = searchEntry.Text?.Trim();
        if (string.IsNullOrWhiteSpace(query)) { searchStatus.Text = "Введи название песни или исполнителя"; return; }
        searchResults.Clear();
        searchStatus.Text = "Ищем треки…";
        try
        {
            var url = $"{AudiusApi}/tracks/search?query={Uri.EscapeDataString(query)}&limit=25";
            using var response = await Http.GetAsync(url);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (!json.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
                throw new InvalidOperationException("Сервис вернул неожиданный ответ.");
            foreach (var item in data.EnumerateArray())
            {
                var id = ReadString(item, "id");
                var name = ReadString(item, "title");
                var artist = item.TryGetProperty("user", out var user) ? ReadString(user, "name") : "Неизвестный исполнитель";
                if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(name))
                    searchResults.Add(new OnlineTrack(id, name, artist));
            }
            searchStatus.Text = searchResults.Count == 0 ? "Ничего не найдено. Попробуй другой запрос." : $"Найдено треков: {searchResults.Count}";
        }
        catch (Exception ex)
        {
            searchStatus.Text = "Не удалось выполнить поиск";
            await DisplayAlert("Ошибка поиска", ex.Message, "OK");
        }
    }

    static string ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

    async Task DownloadTrack(OnlineTrack track)
    {
        try
        {
            searchStatus.Text = $"Скачиваем: {track.Title}";
            var safeName = string.Concat(track.Title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            var path = Path.Combine(FileSystem.AppDataDirectory, $"{safeName}-{track.Id}.mp3");
            if (!File.Exists(path))
            {
                using var response = await Http.GetAsync($"{AudiusApi}/tracks/{Uri.EscapeDataString(track.Id)}/stream", HttpCompletionOption.ResponseHeadersRead);
                response.EnsureSuccessStatusCode();
                await using var input = await response.Content.ReadAsStreamAsync();
                await using var output = File.Create(path);
                await input.CopyToAsync(output);
            }
            if (!tracks.Any(t => t.Path == path)) tracks.Add(new Track(track.Title, path));
            SaveLibrary();
            searchStatus.Text = "Трек сохранён для офлайн-прослушивания";
            await DisplayAlert("Готово", $"«{track.Title}» добавлен в твою музыку.", "OK");
        }
        catch (Exception ex)
        {
            searchStatus.Text = "Не удалось скачать трек";
            await DisplayAlert("Ошибка загрузки", ex.Message, "OK");
        }
    }

    void PlayOnline(OnlineTrack track)
    {
#if ANDROID
        try
        {
            Stop();
            player = new MediaPlayer();
            player.SetDataSource($"{AudiusApi}/tracks/{Uri.EscapeDataString(track.Id)}/stream");
            player.Prepared += (_, _) => MainThread.BeginInvokeOnMainThread(() => player?.Start());
            player.Error += (_, args) => MainThread.BeginInvokeOnMainThread(async () => await DisplayAlert("Ошибка воспроизведения", $"Не удалось открыть «{track.Title}». Попробуй другой трек.", "OK"));
            player.PrepareAsync();
            nowPlaying.Text = $"{track.Title} — {track.Artist}";
        }
        catch (Exception ex) { MainThread.BeginInvokeOnMainThread(async () => await DisplayAlert("Ошибка воспроизведения", ex.Message, "OK")); }
#else
        nowPlaying.Text = track.Title;
#endif
    }

    async Task AddTrack()
    {
        try
        {
            var files = await FilePicker.Default.PickMultipleAsync(new PickOptions { PickerTitle = "Выбери аудиофайлы" });
            foreach (var file in files)
            {
                var dest = Path.Combine(FileSystem.AppDataDirectory, Path.GetFileName(file.FileName));
                await using var input = await file.OpenReadAsync();
                await using var output = File.Create(dest);
                await input.CopyToAsync(output);
                if (!tracks.Any(t => t.Path == dest)) tracks.Add(new Track(Path.GetFileNameWithoutExtension(file.FileName), dest));
            }
            SaveLibrary();
        }
        catch (Exception ex) { await DisplayAlert("Не удалось добавить файл", ex.Message, "OK"); }
    }

    void LoadLibrary()
    {
        var saved = Preferences.Default.Get("library", "");
        foreach (var p in saved.Split('|', StringSplitOptions.RemoveEmptyEntries))
            if (File.Exists(p)) tracks.Add(new Track(Path.GetFileNameWithoutExtension(p), p));
    }
    void SaveLibrary() => Preferences.Default.Set("library", string.Join("|", tracks.Select(t => t.Path)));

    void PlayFile(Track track)
    {
#if ANDROID
        try
        {
            Stop();
            player = new MediaPlayer();
            player.SetDataSource(track.Path);
            player.Prepare();
            player.Start();
            nowPlaying.Text = track.Name;
        }
        catch (Exception ex) { MainThread.BeginInvokeOnMainThread(async () => await DisplayAlert("Ошибка воспроизведения", ex.Message, "OK")); }
#else
        nowPlaying.Text = track.Name;
#endif
    }

    void PlaySelected()
    {
        if (list.SelectedItem is Track t) PlayFile(t);
        else if (tracks.FirstOrDefault() is Track first) PlayFile(first);
    }

    void Stop()
    {
#if ANDROID
        try { player?.Stop(); player?.Release(); player?.Dispose(); } catch { }
        player = null;
#endif
        nowPlaying.Text = "Ничего не играет";
    }

    protected override void OnDisappearing() { base.OnDisappearing(); }
    sealed record Track(string Name, string Path);
    sealed record OnlineTrack(string Id, string Title, string Artist);
}
