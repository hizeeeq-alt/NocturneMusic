using Microsoft.Maui.Controls;
using Microsoft.Maui.Storage;
using System.Collections.ObjectModel;

#if ANDROID
using Android.Media;
#endif

namespace NocturneMusic;

public sealed class MainPage : ContentPage
{
    readonly ObservableCollection<Track> tracks = new();
    readonly CollectionView list;
    readonly Label nowPlaying;
    readonly Entry streamUrl;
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
        streamUrl = new Entry { Placeholder = "https://… ссылка на аудио", TextColor = Colors.White, PlaceholderColor = Color.FromArgb("#77798B"), BackgroundColor = Color.FromArgb("#171824") };
        var stream = MakeButton("Открыть поток", "#252637");
        stream.Clicked += (_, _) => PlayStream();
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
        Content = new ScrollView { Content = new VerticalStackLayout
        {
            Padding = new Thickness(22, 28), Spacing = 16,
            Children =
            {
                new VerticalStackLayout { Spacing = 3, Children = { title, subtitle } },
                new Border { Stroke = Color.FromArgb("#343047"), StrokeThickness = 1, BackgroundColor = Color.FromArgb("#171622"), StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 18 }, Padding = 16, Content = new VerticalStackLayout { Spacing = 12, Children = { new Label { Text = "СЕЙЧАС ИГРАЕТ", FontSize = 10, CharacterSpacing = 2, TextColor = Color.FromArgb("#9B91FF") }, nowPlaying, controls } } },
                add,
                new Label { Text = "МОЯ МУЗЫКА", FontSize = 11, CharacterSpacing = 2, TextColor = Color.FromArgb("#9B91FF"), Margin = new Thickness(0, 8, 0, 0) },
                new Border { Stroke = Color.FromArgb("#292A3A"), StrokeThickness = 1, BackgroundColor = Color.FromArgb("#10111A"), StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 }, Padding = 8, Content = new VerticalStackLayout { Children = { list } }, HeightRequest = 300 },
                new Label { Text = "ОНЛАЙН-ПОТОК", FontSize = 11, CharacterSpacing = 2, TextColor = Color.FromArgb("#9B91FF") },
                streamUrl, stream
            }
        }};
        LoadLibrary();
    }

    Button MakeButton(string text, string color) => new() { Text = text, TextColor = Colors.White, BackgroundColor = Color.FromArgb(color), CornerRadius = 12, HeightRequest = 48, FontAttributes = FontAttributes.Bold };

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

    void PlayStream()
    {
#if ANDROID
        try
        {
            if (!Uri.TryCreate(streamUrl.Text, UriKind.Absolute, out var uri) || (uri.Scheme != "https" && uri.Scheme != "http"))
                throw new InvalidOperationException("Укажи корректную HTTP(S)-ссылку на аудиофайл.");
            Stop();
            player = new MediaPlayer();
            player.SetDataSource(uri.ToString());
            player.PrepareAsync();
            player.Prepared += (_, _) => player?.Start();
            nowPlaying.Text = uri.Host;
        }
        catch (Exception ex) { MainThread.BeginInvokeOnMainThread(async () => await DisplayAlert("Ошибка потока", ex.Message, "OK")); }
#endif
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
}