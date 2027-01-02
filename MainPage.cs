using Microsoft.Maui.Controls;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Storage;
using System.Collections.ObjectModel;
using System.Net.Http;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Maui.ApplicationModel.DataTransfer;

#if ANDROID
using Android.Media;
#endif

namespace NocturneMusic;

public sealed class MainPage : ContentPage
{
    const string AudiusApi = "https://discoveryprovider.audius.co/v1";
    static string SoundCloudClientId = "";
    static DateTimeOffset SoundCloudClientIdExpiresAt = DateTimeOffset.MinValue;
    static readonly SemaphoreSlim SoundCloudClientIdLock = new(1, 1);
    // Each user stores their own Yandex Music OAuth token locally on this device.
    string YandexToken { get; set; } = "";
    string JamendoClientId { get; set; } = "";
    static readonly string[] InvidiousApis = { "https://inv.nadeko.net/api/v1", "https://invidious.nerdvpn.de/api/v1" };
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };

    readonly ObservableCollection<Track> tracks = new();
    readonly ObservableCollection<OnlineTrack> searchResults = new();
    readonly CollectionView list;
    readonly CollectionView onlineList;
    readonly Label nowPlaying;
    readonly Label miniNowPlaying = new() { Text = "Ничего не играет", FontSize = 14, TextColor = Color.FromArgb("#D8D9E2"), LineBreakMode = LineBreakMode.TailTruncation };
    readonly Microsoft.Maui.Controls.Image artwork;
    readonly Button favoriteButton;
    readonly HashSet<string> favorites = new();
    Color adaptiveAccent = Color.FromArgb("#7667F5");
    readonly ObservableCollection<FavoriteItem> favoriteTracks = new();
    readonly CollectionView favoritesList;
    string currentTrackKey = "";
    string currentShareUrl = "";
    string currentTrackTitle = "";
    string currentTrackArtist = "";
    readonly Entry searchEntry;
    readonly Label searchStatus;
    readonly Label moodStatus = new() { Text = "ТВОЁ НАСТРОЕНИЕ: NIGHT", FontSize = 10, CharacterSpacing = 1.6, TextColor = Color.FromArgb("#B7AFFF") };
    readonly List<BoxView> visualizerBars = new();
    string selectedMood = "Night";
#if ANDROID
    MediaPlayer? player;
    bool playbackCompleted;
    OnlineTrack? currentOnlineTrack;
#endif

    public MainPage()
    {
        Title = "Nocturne";
        BackgroundColor = Color.FromArgb("#090A10");

        var title = new Label { Text = "NOCTURNE", FontSize = 25, CharacterSpacing = 4, FontAttributes = FontAttributes.Bold, TextColor = Colors.White };
        var subtitle = new Label { Text = "YOUR MUSIC. YOUR NIGHT.", FontSize = 10, CharacterSpacing = 3, TextColor = Color.FromArgb("#9295A7") };
        nowPlaying = new Label { Text = "Ничего не играет", FontSize = 14, TextColor = Color.FromArgb("#D8D9E2") };
        artwork = new Microsoft.Maui.Controls.Image { Aspect = Aspect.AspectFill, HeightRequest = 112, WidthRequest = 112 };
        favoriteButton = MakeButton("♡  В избранное", "#252637");
        favoriteButton.Clicked += (_, _) => ToggleFavorite();
        var lyricsButton = MakeButton("♫  Текст песни", "#252637");
        lyricsButton.Clicked += async (_, _) => await ShowLyricsAsync();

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

        favoritesList = new CollectionView
        {
            ItemsSource = favoriteTracks,
            SelectionMode = SelectionMode.None,
            EmptyView = new Label { Text = "Здесь появятся треки, которые ты отметишь сердцем.", TextColor = Color.FromArgb("#77798B"), HorizontalTextAlignment = TextAlignment.Center, Margin = 16 }
        };
        favoritesList.ItemTemplate = new DataTemplate(() =>
        {
            var name = new Label { TextColor = Colors.White, FontSize = 13, FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.TailTruncation };
            name.SetBinding(Label.TextProperty, nameof(FavoriteItem.Title));
            var artist = new Label { TextColor = Color.FromArgb("#9295A7"), FontSize = 10, LineBreakMode = LineBreakMode.TailTruncation };
            artist.SetBinding(Label.TextProperty, nameof(FavoriteItem.Artist));
            var remove = MakeButton("♥", "#38283F");
            remove.Clicked += (_, _) =>
            {
                if (remove.BindingContext is FavoriteItem item) RemoveFavorite(item.Key);
            };
            var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 8, Padding = new Thickness(10, 8) };
            row.Add(new VerticalStackLayout { Spacing = 3, Children = { name, artist } }, 0);
            row.Add(remove, 1);
            return new Border { Stroke = Color.FromArgb("#292A3A"), StrokeThickness = 1, BackgroundColor = Color.FromArgb("#151621"), StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 }, Content = row, Margin = new Thickness(0, 3) };
        });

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
        var clearSearchButton = new Button { Text = "×", FontSize = 25, TextColor = Color.FromArgb("#C9C7D5"), BackgroundColor = Color.FromArgb("#252637"), WidthRequest = 48, HeightRequest = 48, Padding = 0, CornerRadius = 12 };
        clearSearchButton.Clicked += (_, _) => { searchEntry.Text = ""; searchResults.Clear(); if (searchStatus != null) searchStatus.Text = "Введи название песни или исполнителя"; searchEntry.Focus(); };
        var searchField = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 6 };
        searchField.Add(searchEntry, 0); searchField.Add(clearSearchButton, 1);
        var searchButton = MakeButton("⌕  Найти музыку", "#7667F5");
        searchButton.Clicked += async (_, _) => await SearchMusic();
        searchStatus = new Label { Text = "Поиск по русскому и мировому каталогам: YouTube Music, Яндекс и Audius", FontSize = 11, TextColor = Color.FromArgb("#888A9C") };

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
            var source = new Label { TextColor = Color.FromArgb("#A99FFF"), FontSize = 9 };
            source.SetBinding(Label.TextProperty, nameof(OnlineTrack.SourceLabel));
            source.GestureRecognizers.Add(new TapGestureRecognizer
            {
                Command = new Command(async () =>
                {
                    if (source.BindingContext is OnlineTrack item && !string.IsNullOrWhiteSpace(item.ExternalUrl))
                        try { await Launcher.Default.OpenAsync(item.ExternalUrl); } catch { }
                })
            });
            var textStack = new VerticalStackLayout { Spacing = 3, Children = { name, artist, source }, VerticalOptions = LayoutOptions.Center };
            var playOnline = new Button { Text = "▶", TextColor = Colors.White, BackgroundColor = Color.FromArgb("#7667F5"), CornerRadius = 10, WidthRequest = 46, HeightRequest = 42, Padding = 0 };
            playOnline.Clicked += (sender, _) => { if (sender is Button b && b.BindingContext is OnlineTrack t) PlayOnline(t); };
            var download = new Button { Text = "↓", TextColor = Colors.White, BackgroundColor = Color.FromArgb("#252637"), CornerRadius = 10, WidthRequest = 46, HeightRequest = 42, Padding = 0 };
            download.SetBinding(IsEnabledProperty, new Binding(nameof(OnlineTrack.OfflineAllowed)));
            download.Clicked += async (sender, _) => { if (sender is Button b && b.BindingContext is OnlineTrack t && t.CanDownload) await DownloadTrack(t); };
            var buttons = new HorizontalStackLayout { Spacing = 6, Children = { playOnline, download } };
            var grid = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 8, Padding = new Thickness(10, 8) };
            grid.Add(textStack, 0); grid.Add(buttons, 1);
            return new Border { Stroke = Color.FromArgb("#292A3A"), StrokeThickness = 1, BackgroundColor = Color.FromArgb("#151621"), StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 }, Content = grid, Margin = new Thickness(0, 4) };
        });

        var playerCard = new Border
        {
            Stroke = Color.FromArgb("#343047"), StrokeThickness = 1,
            BackgroundColor = Color.FromArgb("#D91A1B25"),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 20 },
            Padding = 15,
            Content = new VerticalStackLayout
            {
                Spacing = 10,
                Children =
                {
                    new Label { Text = "СЕЙЧАС ИГРАЕТ", FontSize = 9, CharacterSpacing = 2, TextColor = Color.FromArgb("#A99FFF") },
                    new HorizontalStackLayout { Spacing = 12, Children = { artwork, new VerticalStackLayout { Spacing = 7, VerticalOptions = LayoutOptions.Center, Children = { nowPlaying, favoriteButton } } } },
                    controls,
                    lyricsButton
                }
            }
        };
        var shareButton = MakeButton("↗  Поделиться тем, что слушаю", "#252637");
        shareButton.Clicked += async (_, _) => await ShareCurrentTrack();
        var greeting = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        greeting.Add(new VerticalStackLayout { Spacing = 3, Children =
        {
            new Label { Text = "ТВОЯ НОЧЬ. ТВОЙ ЗВУК.", FontSize = 9, CharacterSpacing = 2.2, TextColor = Color.FromArgb("#A99FFF") },
            new Label { Text = "Погрузись в музыку", FontSize = 27, FontAttributes = FontAttributes.Bold, TextColor = Colors.White }
        }}, 0);
        greeting.Add(new Border { WidthRequest = 42, HeightRequest = 42, Stroke = Color.FromArgb("#39334F"), BackgroundColor = Color.FromArgb("#191824"), StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 21 }, Content = new Label { Text = "☾", FontSize = 23, TextColor = Color.FromArgb("#C5BBFF"), HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center } }, 1);
        var playerHeading = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        playerHeading.Add(new Label { Text = "Продолжить звучание", FontSize = 19, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, VerticalTextAlignment = TextAlignment.Center }, 0);
        playerHeading.Add(new Label { Text = "PLAYER", FontSize = 9, CharacterSpacing = 1.5, TextColor = Color.FromArgb("#77738E"), VerticalTextAlignment = TextAlignment.Center }, 1);
        var homeView = new ScrollView { Content = new VerticalStackLayout
        {
            Padding = new Thickness(18, 20, 18, 30), Spacing = 18,
            Children =
            {
                CreateHeader(),
                greeting,
                new Border
                {
                    Stroke = Color.FromArgb("#252735"), StrokeThickness = 1,
                    BackgroundColor = Color.FromArgb("#11131B"),
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 20 },
                    Padding = new Thickness(16, 15),
                    Content = new VerticalStackLayout { Spacing = 12, Children =
                    {
                        new Label { Text = "✦  NOCTURNE MOOD", FontSize = 10, CharacterSpacing = 2, TextColor = Color.FromArgb("#C6B9FF") },
                        new Label { Text = "Музыка, которая\nчувствует момент.", FontSize = 28, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, LineHeight = 1.05 },
                        new Label { Text = "Выбери состояние — мы найдём звучание твоего вечера.", FontSize = 12, TextColor = Color.FromArgb("#C1BDCE") },
                        CreateVisualizer(),
                        moodStatus,
                        new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = new HorizontalStackLayout { Spacing = 6, Children =
                        {
                            CreateMoodButton("Night"), CreateMoodButton("Dream"), CreateMoodButton("Melancholy"), CreateMoodButton("Energy")
                        }}},
                        CreateDiscoverButton()
                    }}
                },
                playerHeading,
                playerCard,
                new VerticalStackLayout { Spacing = 10, Children =
                {
                    new Label { Text = "Музыкальные путешествия", FontSize = 19, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                    new Label { Text = "Выбери атмосферу и отправляйся в путь.", FontSize = 11, TextColor = Color.FromArgb("#89899C") },
                    new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = new HorizontalStackLayout { Spacing = 9, Children =
                    {
                        CreateJourneyButton("🌧", "После дождя", "rainy night ambient"),
                        CreateJourneyButton("✧", "Космос", "space ambient"),
                        CreateJourneyButton("☾", "Ночная дорога", "night drive synthwave"),
                        CreateJourneyButton("🌌", "Тихий город", "late night city chill")
                    }}}
                }},
                new Border
                {
                    Stroke = Color.FromArgb("#29283A"), StrokeThickness = 1,
                    BackgroundColor = Color.FromArgb("#12131D"),
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 18 },
                    Padding = 15,
                    Content = new VerticalStackLayout { Spacing = 7, Children =
                    {
                        new Label { Text = "ТВОЯ МУЗЫКА — ТВОИ ПРАВИЛА", FontSize = 9, CharacterSpacing = 1.5, TextColor = Color.FromArgb("#A99FFF") },
                        new Label { Text = "Собери свою ночную коллекцию", FontSize = 17, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                        new Label { Text = "Добавляй любимые треки, сохраняй музыку офлайн и возвращайся к ней в любой момент.", FontSize = 11, TextColor = Color.FromArgb("#9292A4") },
                        new Label { Text = "Твоя коллекция всегда под рукой.", FontSize = 10, TextColor = Color.FromArgb("#77798B") }
                    }}
                },
                shareButton
            }
        }};
        var searchView = new ScrollView { Content = new VerticalStackLayout
        {
            Padding = new Thickness(18, 20, 18, 28), Spacing = 15,
            Children =
            {
                CreateHeader(),
                new Label { Text = "Найди своё\nзвучание.", FontSize = 31, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, LineHeight = 1.02 },
                new Label { Text = "Ищи по названию, исполнителю или настроению.", FontSize = 11, TextColor = Color.FromArgb("#9295A7") },
                new Border
                {
                    Stroke = Color.FromArgb("#51477A"), StrokeThickness = 1,
                    Background = new LinearGradientBrush(new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb("#28223D"), 0),
                        new GradientStop(Color.FromArgb("#171722"), 1)
                    }, new Point(0,0), new Point(1,1)),
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 20 },
                    Padding = 12,
                    Content = new VerticalStackLayout { Spacing = 9, Children =
                    {
                        new Label { Text = "ПОИСК МУЗЫКИ", FontSize = 9, CharacterSpacing = 1.8, TextColor = Color.FromArgb("#B7AFFF") },
                        searchField,
                        searchButton
                    }}
                },
                MakeNocturneServerSettingsButton(),
                MakeYandexSettingsButton(),
                MakeJamendoSettingsButton(),
                new Label { Text = "БЫСТРЫЙ ПОИСК", FontSize = 9, CharacterSpacing = 1.7, TextColor = Color.FromArgb("#888A9C") },
                new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = new HorizontalStackLayout { Spacing = 7, Children =
                {
                    CreateQuickSearchButton("🇷🇺 Русская", "русская музыка популярные песни"),
                    CreateQuickSearchButton("🇰🇿 Қазақша", "қазақша әндер қазақстандық әншілер"),
                    CreateQuickSearchButton("🌍 English", "popular international music")
                }}},
                searchStatus,
                new Border { Stroke = Color.FromArgb("#292A3A"), StrokeThickness = 1, BackgroundColor = Color.FromArgb("#D9161720"), StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 18 }, Padding = 8, Content = onlineList, HeightRequest = 520 }
            }
        }};
        var libraryView = new ScrollView { Content = new VerticalStackLayout
        {
            Padding = new Thickness(18, 20, 18, 28), Spacing = 15,
            Children =
            {
                CreateHeader(),
                new Label { Text = "Твоя музыка.\nТвоя история.", FontSize = 30, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, LineHeight = 1.02 },
                new Label { Text = "Коллекция, которая звучит именно как ты.", FontSize = 11, TextColor = Color.FromArgb("#9295A7") },
                new Border
                {
                    Stroke = Color.FromArgb("#51477A"), StrokeThickness = 1,
                    Background = new LinearGradientBrush(new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb("#302744"), 0),
                        new GradientStop(Color.FromArgb("#171722"), 1)
                    }, new Point(0,0), new Point(1,1)),
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 20 },
                    Padding = 16,
                    Content = new VerticalStackLayout { Spacing = 8, Children =
                    {
                        new Label { Text = "ТВОЯ КОЛЛЕКЦИЯ", FontSize = 9, CharacterSpacing = 1.8, TextColor = Color.FromArgb("#B7AFFF") },
                        new Label { Text = "Сохраняй моменты в музыке.", FontSize = 19, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                        new Label { Text = "Добавляй любимые аудиофайлы и возвращайся к ним офлайн.", FontSize = 11, TextColor = Color.FromArgb("#B0ADBD") },
                        add
                    }}
                },
                new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, Children =
                {
                    new Label { Text = "Треки", FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                    new Label { Text = "LOCAL LIBRARY", FontSize = 8, CharacterSpacing = 1.2, TextColor = Color.FromArgb("#77738E"), VerticalTextAlignment = TextAlignment.Center }
                }},
                new Border { Stroke = Color.FromArgb("#292A3A"), StrokeThickness = 1, BackgroundColor = Color.FromArgb("#D9161720"), StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 18 }, Padding = 8, Content = list, HeightRequest = 400 },
                new Label { Text = "Избранное", FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                new Border { Stroke = Color.FromArgb("#29283A"), StrokeThickness = 1, BackgroundColor = Color.FromArgb("#12131D"), StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 }, Padding = 8, Content = favoritesList, HeightRequest = 250 }
            }
        }};
        var pages = new Grid { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) }, BackgroundColor = Color.FromArgb("#08090D") };
        pages.Add(homeView, 0, 0);
        pages.Add(searchView, 0, 0);
        pages.Add(libraryView, 0, 0);
        searchView.IsVisible = false;
        libraryView.IsVisible = false;
        var miniPlay = new Button
        {
            Text = "▶", FontSize = 13, TextColor = Colors.White, BackgroundColor = Color.FromArgb("#514A82"),
            WidthRequest = 40, HeightRequest = 40, MinimumWidthRequest = 40, MinimumHeightRequest = 40,
            Padding = 0, CornerRadius = 12, VerticalOptions = LayoutOptions.Center
        };
        miniPlay.Clicked += (_, _) => TogglePlayback();
        var miniStop = new Button
        {
            Text = "■", FontSize = 12, TextColor = Color.FromArgb("#D8D9E2"), BackgroundColor = Color.FromArgb("#252637"),
            WidthRequest = 40, HeightRequest = 40, MinimumWidthRequest = 40, MinimumHeightRequest = 40,
            Padding = 0, CornerRadius = 12, VerticalOptions = LayoutOptions.Center
        };
        miniStop.Clicked += (_, _) => Stop();
        miniNowPlaying.FontSize = 13;
        miniNowPlaying.FontAttributes = FontAttributes.Bold;
        miniNowPlaying.MaxLines = 1;
        miniNowPlaying.WidthRequest = -1;
        var miniInfo = new VerticalStackLayout
        {
            Spacing = 3, VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = "СЕЙЧАС В NOCTURNE", FontSize = 8, CharacterSpacing = 1.3, TextColor = Color.FromArgb("#A99FFF"), LineBreakMode = LineBreakMode.NoWrap },
                miniNowPlaying
            }
        };
        var miniControls = new HorizontalStackLayout
        {
            Spacing = 6, VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.End,
            Children = { miniPlay, miniStop }
        };
        var miniContent = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 10, VerticalOptions = LayoutOptions.Center
        };
        miniContent.Add(miniInfo, 0, 0);
        miniContent.Add(miniControls, 1, 0);
        var miniPlayer = new Border
        {
            Stroke = Color.FromArgb("#51477A"), StrokeThickness = 1, BackgroundColor = Color.FromArgb("#E51B1C24"),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 17 }, Padding = new Thickness(12, 8),
            Margin = new Thickness(14, 4, 14, 7), MinimumHeightRequest = 62,
            Content = miniContent
        };
        var miniTap = new TapGestureRecognizer();
        miniTap.Tapped += async (_, _) => await ShowFullPlayerAsync();
        miniPlayer.GestureRecognizers.Add(miniTap);
        var homeTab = MakeButton("⌂  Главная", "#514A82");
        var searchTab = MakeButton("⌕  Поиск", "#20212B");
        var libraryTab = MakeButton("♫  Медиатека", "#20212B");
        var tabs = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 7, Padding = new Thickness(12, 4, 12, 12), BackgroundColor = Color.FromArgb("#F008090D") };
        tabs.Add(homeTab, 0); tabs.Add(searchTab, 1); tabs.Add(libraryTab, 2);
        void ShowTab(int index)
        {
            homeView.IsVisible = index == 0;
            searchView.IsVisible = index == 1;
            libraryView.IsVisible = index == 2;
            homeTab.BackgroundColor = index == 0 ? Color.FromArgb("#514A82") : Color.FromArgb("#20212B");
            searchTab.BackgroundColor = index == 1 ? Color.FromArgb("#514A82") : Color.FromArgb("#20212B");
            libraryTab.BackgroundColor = index == 2 ? Color.FromArgb("#514A82") : Color.FromArgb("#20212B");
        }
        homeTab.Clicked += (_, _) => ShowTab(0);
        searchTab.Clicked += (_, _) => ShowTab(1);
        libraryTab.Clicked += (_, _) => ShowTab(2);
        Content = new Grid { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) }, Children = { pages, miniPlayer, tabs } };
        Grid.SetRow(miniPlayer, 1);
        Grid.SetRow(tabs, 2);
         LoadLibrary();
        Dispatcher.StartTimer(TimeSpan.FromMilliseconds(180), () =>
        {
            var random = Random.Shared;
            foreach (var bar in visualizerBars) bar.HeightRequest = random.Next(5, 35);
            return true;
        });
    }

    VerticalStackLayout CreateHeader() => new() { Spacing = 3, Children =
    {
        new Label { Text = "NOCTURNE", FontSize = 25, CharacterSpacing = 4, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
        new Label { Text = "YOUR MUSIC. YOUR NIGHT.", FontSize = 10, CharacterSpacing = 3, TextColor = Color.FromArgb("#9295A7") }
    }};

    void SetNowPlaying(string text)
    {
        nowPlaying.Text = text;
        miniNowPlaying.Text = text;
    }

    View CreateVisualizer()
    {
        var row = new HorizontalStackLayout { Spacing = 4, HeightRequest = 42, VerticalOptions = LayoutOptions.End, HorizontalOptions = LayoutOptions.Center };
        for (var i = 0; i < 24; i++)
        {
            var bar = new BoxView { WidthRequest = 4, HeightRequest = Random.Shared.Next(7, 34), BackgroundColor = i % 4 == 0 ? Color.FromArgb("#B8AFFF") : Color.FromArgb("#7667F5"), CornerRadius = 2, VerticalOptions = LayoutOptions.End };
            visualizerBars.Add(bar);
            row.Children.Add(bar);
        }
        return row;
    }

    Button CreateMoodButton(string mood)
    {
        var button = new Button { Text = mood, FontSize = 10, Padding = new Thickness(9, 5), HeightRequest = 34, CornerRadius = 17, BackgroundColor = mood == selectedMood ? Color.FromArgb("#6259A0") : Color.FromArgb("#222333"), TextColor = Colors.White };
        button.Clicked += (_, _) =>
        {
            selectedMood = mood;
            moodStatus.Text = $"ТВОЁ НАСТРОЕНИЕ: {mood.ToUpperInvariant()}";
            foreach (var child in ((HorizontalStackLayout)button.Parent).Children.OfType<Button>())
                child.BackgroundColor = child == button ? Color.FromArgb("#6259A0") : Color.FromArgb("#222333");
        };
        return button;
    }

    Button CreateDiscoverButton()
    {
        var button = MakeButton("✦  Открыть музыку под настроение", "#514A82");
        button.Clicked += async (_, _) => await DiscoverForMood();
        return button;
    }

    Button CreateQuickSearchButton(string title, string query)
    {
        var button = new Button { Text = title, FontSize = 10, Padding = new Thickness(9, 4), HeightRequest = 34, CornerRadius = 17, BackgroundColor = Color.FromArgb("#202131"), TextColor = Color.FromArgb("#E7E4F5") };
        button.Clicked += async (_, _) => { searchEntry.Text = query; await SearchMusic(); };
        return button;
    }

    Button CreateJourneyButton(string symbol, string title, string query)
    {
        var button = new Button { Text = $"{symbol}\n{title}", FontSize = 10, HeightRequest = 76, WidthRequest = 94, CornerRadius = 14, BackgroundColor = Color.FromArgb("#1C1C2A"), TextColor = Color.FromArgb("#E7E4F5"), Padding = 7, LineBreakMode = LineBreakMode.WordWrap };
        button.Clicked += async (_, _) =>
        {
            searchEntry.Text = query;
            await SearchMusic();
        };
        return button;
    }

    async Task DiscoverForMood()
    {
        var query = selectedMood switch
        {
            "Dream" => "dream pop ambient",
            "Melancholy" => "melancholic indie",
            "Energy" => "electronic energy",
            _ => "night ambient"
        };
        searchEntry.Text = query;
        await SearchMusic();
    }

    async Task ShareCurrentTrack()
    {
        var current = nowPlaying.Text;
        if (string.IsNullOrWhiteSpace(current) || current == "Ничего не играет")
        {
            await DisplayAlert("Nocturne", "Сначала включи трек, которым хочешь поделиться.", "OK");
            return;
        }
        await Share.Default.RequestAsync(new ShareTextRequest
        {
            Title = "Слушаю в Nocturne Music",
            Text = $"Сейчас слушаю: {current} — вместе с Nocturne Music 🌙" + (string.IsNullOrWhiteSpace(currentShareUrl) ? "" : $"\n{currentShareUrl}")
        });
    }

    Button MakeButton(string text, string color) => new() { Text = text, TextColor = Colors.White, BackgroundColor = Color.FromArgb(color), CornerRadius = 12, HeightRequest = 48, FontAttributes = FontAttributes.Bold };

    async Task SearchMusic()
    {
        var query = searchEntry.Text?.Trim();
        if (string.IsNullOrWhiteSpace(query)) { searchStatus.Text = "Введи название песни или исполнителя"; return; }
        searchResults.Clear();
        searchStatus.Text = string.IsNullOrWhiteSpace(JamendoClientId)
            ? "Ищем в SoundCloud, YouTube Music (RU/KZ), Яндекс Музыке, Audius и YouTube…"
            : "Ищем в Jamendo, SoundCloud, YouTube Music (RU/KZ), Яндекс Музыке, Audius и YouTube…";
        var found = new List<OnlineTrack>();
        var errors = new List<string>();

        var nocturneTask = string.IsNullOrWhiteSpace(NocturneServerUrl)
            ? Task.CompletedTask
            : SearchNocturneServerAsync(query, found, errors);

        var audiusTask = Task.Run(async () =>
        {
            try
            {
                var url = $"{AudiusApi}/tracks/search?query={Uri.EscapeDataString(query)}&limit=25";
                using var response = await Http.GetAsync(url);
                response.EnsureSuccessStatusCode();
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                if (!json.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return;
                foreach (var item in data.EnumerateArray())
                {
                    var id = ReadString(item, "id");
                    var name = ReadString(item, "title");
                    var artist = item.TryGetProperty("user", out var user) ? ReadString(user, "name") : "Неизвестный исполнитель";
                    var artworkUrl = item.TryGetProperty("artwork", out var art) ? ReadString(art, "150x150") : "";
                    var permalink = ReadString(item, "permalink");
                    if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(name))
                        lock (found) found.Add(new OnlineTrack(id, name, artist, artworkUrl, permalink, "Audius · полный трек", "", "", true));
                }
            }
            catch { lock (errors) errors.Add("Audius"); }
        });

        var yandexTask = string.IsNullOrWhiteSpace(YandexToken) ? Task.CompletedTask : SearchYandexAsync(query, found, errors);
        var youTubeMusicTask = SearchYouTubeMusicAsync(query, found, errors);
        var soundCloudTask = SearchSoundCloudAsync(query, found, errors);
        var jamendoTask = string.IsNullOrWhiteSpace(JamendoClientId) ? Task.CompletedTask : SearchJamendoAsync(query, found, errors);

        var videoTask = Task.Run(async () =>
        {
            foreach (var api in InvidiousApis)
            {
                try
                {
                    var url = $"{api}/search?q={Uri.EscapeDataString(query)}&type=video&sort_by=relevance";
                    using var response = await Http.GetAsync(url);
                    response.EnsureSuccessStatusCode();
                    using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                    if (json.RootElement.ValueKind != JsonValueKind.Array) continue;
                    foreach (var item in json.RootElement.EnumerateArray())
                    {
                        if (ReadString(item, "type") != "video") continue;
                        var id = ReadString(item, "videoId");
                        var name = ReadString(item, "title");
                        var artist = ReadString(item, "author");
                        var thumbs = item.TryGetProperty("videoThumbnails", out var thumbnails) && thumbnails.ValueKind == JsonValueKind.Array ? thumbnails : default;
                        var artworkUrl = "";
                        if (thumbs.ValueKind == JsonValueKind.Array)
                            foreach (var thumb in thumbs.EnumerateArray())
                                if (ReadString(thumb, "quality") is "medium" or "high") { artworkUrl = ReadString(thumb, "url"); break; }
                        if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(name))
                            lock (found) found.Add(new OnlineTrack("youtube:" + id, name, artist, artworkUrl, "", "YouTube · открыть источник", "", "https://www.youtube.com/watch?v=" + Uri.EscapeDataString(id), false));
                    }
                    return;
                }
                catch { }
            }
            lock (errors) errors.Add("YouTube-поиск");
        });

        await Task.WhenAll(audiusTask, videoTask, yandexTask, youTubeMusicTask, soundCloudTask, jamendoTask, nocturneTask);
        var unique = found
            .GroupBy(t => NormalizeTrackText(t.Title) + "|" + NormalizeTrackText(t.Artist), StringComparer.Ordinal)
            .Select(group => group.OrderByDescending(t => t.Id.StartsWith("nocturne:", StringComparison.Ordinal)).ThenByDescending(t => t.Id.StartsWith("yandex:", StringComparison.Ordinal)).ThenByDescending(t => t.Id.StartsWith("soundcloud:", StringComparison.Ordinal)).ThenByDescending(t => t.CanDownload).ThenByDescending(t => t.Id.StartsWith("youtube-music:", StringComparison.Ordinal)).First())
            .OrderByDescending(t => t.Id.StartsWith("nocturne:", StringComparison.Ordinal))
            .ThenByDescending(t => t.CanDownload)
            .ThenByDescending(t => t.Id.StartsWith("youtube-music:", StringComparison.Ordinal))
            .ThenBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase)
            .Take(50)
            .ToList();
        foreach (var track in unique) searchResults.Add(track);

        var playableCount = unique.Count(t => t.CanDownload || t.Id.StartsWith("jamendo:", StringComparison.Ordinal));
        var externalCount = unique.Count - playableCount;
        searchStatus.Text = unique.Count > 0
            ? $"Найдено: {unique.Count} · в приложении: {playableCount} · внешние источники: {externalCount}"
            : (errors.Count > 0 ? "Источники временно недоступны или ничего не найдено." : "Ничего не найдено. Попробуй другой запрос.");
    }


    string NocturneServerUrl => Preferences.Default.Get("nocturne_server_url", "").Trim().TrimEnd('/');

    Button MakeNocturneServerSettingsButton()
    {
        var button = MakeButton("♫  Каталог Nocturne · офлайн-музыка", "#302744");
        button.Clicked += async (_, _) =>
        {
            var current = NocturneServerUrl;
            var value = await DisplayPromptAsync(
                "Сервер Nocturne",
                "Вставь HTTPS-адрес сервера. Пока сервер не размещён, поле можно оставить пустым.",
                "Сохранить", "Отмена", "https://music.example.com", 240,
                Keyboard.Url, current);
            if (value is null) return;
            value = value.Trim().TrimEnd('/');
            if (!string.IsNullOrWhiteSpace(value))
            {
                if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
                    || (uri.Scheme != Uri.UriSchemeHttps && !(uri.IsLoopback && uri.Scheme == Uri.UriSchemeHttp)))
                {
                    await DisplayAlert("Неверный адрес", "Используй HTTPS-адрес сервера. HTTP разрешён только для localhost.", "OK");
                    return;
                }
            }
            Preferences.Default.Set("nocturne_server_url", value);
            await DisplayAlert("Сохранено", string.IsNullOrWhiteSpace(value)
                ? "Серверный каталог отключён."
                : "Адрес сервера сохранён. Теперь поиск будет включать его каталог.", "OK");
        };
        return button;
    }

    async Task SearchNocturneServerAsync(string query, List<OnlineTrack> found, List<string> errors)
    {
        try
        {
            var baseUrl = NocturneServerUrl;
            using var response = await Http.GetAsync($"{baseUrl}/api/catalog?query={Uri.EscapeDataString(query)}");
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (json.RootElement.ValueKind != JsonValueKind.Array) return;
            foreach (var item in json.RootElement.EnumerateArray())
            {
                var id = ReadString(item, "id");
                var title = ReadString(item, "title");
                var artist = ReadString(item, "artist");
                var offlineAllowed = item.TryGetProperty("offlineAllowed", out var allowed) && allowed.ValueKind == JsonValueKind.True;
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(title) || !offlineAllowed) continue;
                var downloadUrl = $"{baseUrl}/api/tracks/{Uri.EscapeDataString(id)}/download";
                lock (found)
                    found.Add(new OnlineTrack("nocturne:" + id, title, artist, "", "", "Nocturne · офлайн-каталог", downloadUrl, "", true));
            }
        }
        catch { lock (errors) errors.Add("Сервер Nocturne"); }
    }

    async Task SearchJamendoAsync(string query, List<OnlineTrack> found, List<string> errors)
    {
        try
        {
            var url = "https://api.jamendo.com/v3.0/tracks/?client_id=" + Uri.EscapeDataString(JamendoClientId) +
                      "&format=json&limit=25&type=single+albumtrack&audioformat=mp32&imagesize=300&include=licenses&search=" +
                      Uri.EscapeDataString(query);
            using var response = await Http.GetAsync(url);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (!json.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
                return;

            foreach (var item in results.EnumerateArray())
            {
                var id = ReadString(item, "id");
                var title = ReadString(item, "name");
                var artist = ReadString(item, "artist_name");
                var audio = ReadString(item, "audio");
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(title) ||
                    string.IsNullOrWhiteSpace(audio) || !Uri.TryCreate(audio, UriKind.Absolute, out var audioUri) ||
                    audioUri.Scheme != Uri.UriSchemeHttps)
                    continue;

                var artwork = ReadString(item, "image");
                if (string.IsNullOrWhiteSpace(artwork)) artwork = ReadString(item, "album_image");
                var permalink = ReadString(item, "shareurl");
                if (string.IsNullOrWhiteSpace(permalink)) permalink = ReadString(item, "shorturl");
                var license = ReadString(item, "license_ccurl");
                var licenseLabel = license.Contains("by-nc-sa", StringComparison.OrdinalIgnoreCase) ? "CC BY-NC-SA"
                    : license.Contains("by-nc-nd", StringComparison.OrdinalIgnoreCase) ? "CC BY-NC-ND"
                    : license.Contains("by-nc", StringComparison.OrdinalIgnoreCase) ? "CC BY-NC"
                    : license.Contains("by-sa", StringComparison.OrdinalIgnoreCase) ? "CC BY-SA"
                    : license.Contains("by-nd", StringComparison.OrdinalIgnoreCase) ? "CC BY-ND"
                    : license.Contains("/by/", StringComparison.OrdinalIgnoreCase) ? "CC BY" : "Creative Commons";
                var duration = item.TryGetProperty("duration", out var durationNode) && durationNode.TryGetInt32(out var seconds)
                    ? seconds : 0;
                if (duration > 0 && duration < 20) continue;

                lock (found)
                    found.Add(new OnlineTrack("jamendo:" + id, title, string.IsNullOrWhiteSpace(artist) ? "Независимый исполнитель" : artist,
                        artwork, permalink, "Jamendo · " + licenseLabel + " · страница трека ↗", audio, permalink, false));
            }
        }
        catch { lock (errors) errors.Add("Jamendo"); }
    }

    async Task SearchSoundCloudAsync(string query, List<OnlineTrack> found, List<string> errors)
    {
        try
        {
            var clientId = await GetSoundCloudClientIdAsync();
            var url = "https://api-v2.soundcloud.com/search/tracks?q=" + Uri.EscapeDataString(query) +
                      "&limit=25&client_id=" + Uri.EscapeDataString(clientId);
            using var response = await Http.GetAsync(url);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (!json.RootElement.TryGetProperty("collection", out var collection) || collection.ValueKind != JsonValueKind.Array)
                return;

            foreach (var item in collection.EnumerateArray())
            {
                var id = item.TryGetProperty("id", out var idNode) ? idNode.ToString() : "";
                var title = ReadString(item, "title");
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(title)) continue;
                var policy = ReadString(item, "policy");
                if (policy is "SNIP" or "BLOCK" || (item.TryGetProperty("snipped", out var snipped) && snipped.ValueKind == JsonValueKind.True))
                    continue;
                if (!item.TryGetProperty("media", out var media) ||
                    !media.TryGetProperty("transcodings", out var transcodings) ||
                    transcodings.ValueKind != JsonValueKind.Array)
                    continue;

                var playable = transcodings.EnumerateArray().Where(IsPlayableSoundCloudTranscoding).ToList();
                if (playable.Count == 0) continue;
                var canDownload = playable.Any(t => ReadString(t.GetProperty("format"), "protocol") == "progressive");
                var artist = item.TryGetProperty("user", out var user)
                    ? (ReadString(user, "username") is { Length: > 0 } username ? username : ReadString(user, "name"))
                    : "";
                if (string.IsNullOrWhiteSpace(artist) && item.TryGetProperty("publisher_metadata", out var metadata))
                    artist = ReadString(metadata, "artist");
                if (string.IsNullOrWhiteSpace(artist)) artist = "SoundCloud";
                var artwork = ReadString(item, "artwork_url");
                if (string.IsNullOrWhiteSpace(artwork) && item.TryGetProperty("user", out var artistNode))
                    artwork = ReadString(artistNode, "avatar_url");
                if (!string.IsNullOrWhiteSpace(artwork))
                    artwork = artwork.Replace("-large", "-t500x500", StringComparison.Ordinal);
                var permalink = ReadString(item, "permalink_url");
                var duration = item.TryGetProperty("full_duration", out var fullDuration) && fullDuration.TryGetInt64(out var fullMs)
                    ? fullMs : (item.TryGetProperty("duration", out var durationNode) && durationNode.TryGetInt64(out var ms) ? ms : 0);
                if (duration > 0 && duration <= 30000) continue;

                lock (found)
                    found.Add(new OnlineTrack("soundcloud:" + id, title, artist, artwork, permalink,
                        canDownload ? "SoundCloud · полный трек" : "SoundCloud · потоковое воспроизведение",
                        "", permalink, canDownload));
            }
        }
        catch { lock (errors) errors.Add("SoundCloud"); }
    }

    static bool IsPlayableSoundCloudTranscoding(JsonElement transcoding)
    {
        if (!transcoding.TryGetProperty("format", out var format)) return false;
        var protocol = ReadString(format, "protocol").ToLowerInvariant();
        var mime = ReadString(format, "mime_type").ToLowerInvariant();
        var preset = ReadString(transcoding, "preset").ToLowerInvariant();
        if (protocol is not ("progressive" or "hls")) return false;
        if (preset == "abr_sq" || mime.Contains("mpegurl", StringComparison.Ordinal)) return false;
        if (protocol.Contains("encrypted") || protocol.Contains("drm") ||
            mime.Contains("encrypted") || mime.Contains("drm") || mime.Contains("fairplay"))
            return false;
        return !string.IsNullOrWhiteSpace(ReadString(transcoding, "url"));
    }

    async Task<string> GetSoundCloudClientIdAsync(bool forceRefresh = false)
    {
        if (!forceRefresh && !string.IsNullOrWhiteSpace(SoundCloudClientId) &&
            SoundCloudClientIdExpiresAt > DateTimeOffset.UtcNow)
            return SoundCloudClientId;

        await SoundCloudClientIdLock.WaitAsync();
        try
        {
            if (!forceRefresh && !string.IsNullOrWhiteSpace(SoundCloudClientId) &&
                SoundCloudClientIdExpiresAt > DateTimeOffset.UtcNow)
                return SoundCloudClientId;

            using var homepage = await Http.GetAsync("https://soundcloud.com");
            homepage.EnsureSuccessStatusCode();
            var html = await homepage.Content.ReadAsStringAsync();
            var scripts = Regex.Matches(html, @"src=""(https://a-v2\.sndcdn\.com/assets/[^""]+\.js)""")
                .Select(m => m.Groups[1].Value).TakeLast(8).Reverse().ToList();
            foreach (var scriptUrl in scripts)
            {
                try
                {
                    var script = await Http.GetStringAsync(scriptUrl);
                    var match = Regex.Match(script, @"client_id\s*[:=]\s*[""']([a-zA-Z0-9]{32})[""']");
                    if (!match.Success) continue;
                    SoundCloudClientId = match.Groups[1].Value;
                    SoundCloudClientIdExpiresAt = DateTimeOffset.UtcNow.AddMinutes(25);
                    return SoundCloudClientId;
                }
                catch { }
            }
            throw new InvalidOperationException("SoundCloud временно не выдал данные для поиска. Попробуй позже.");
        }
        finally { SoundCloudClientIdLock.Release(); }
    }

    async Task<string> ResolveSoundCloudStreamUrlAsync(string trackKey)
    {
        var id = trackKey.StartsWith("soundcloud:", StringComparison.Ordinal)
            ? trackKey.Substring("soundcloud:".Length) : trackKey;
        if (string.IsNullOrWhiteSpace(id)) throw new InvalidOperationException("Не удалось определить ID трека SoundCloud.");

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var clientId = await GetSoundCloudClientIdAsync(attempt > 0);
            using var trackResponse = await Http.GetAsync("https://api-v2.soundcloud.com/tracks/" +
                Uri.EscapeDataString(id) + "?client_id=" + Uri.EscapeDataString(clientId));
            if ((int)trackResponse.StatusCode is 401 or 403) continue;
            trackResponse.EnsureSuccessStatusCode();
            using var trackJson = JsonDocument.Parse(await trackResponse.Content.ReadAsStringAsync());
            var track = trackJson.RootElement;
            if (ReadString(track, "policy") is "SNIP" or "BLOCK" ||
                (track.TryGetProperty("snipped", out var snipped) && snipped.ValueKind == JsonValueKind.True))
                throw new InvalidOperationException("SoundCloud разрешает только короткий фрагмент этого трека.");

            if (!track.TryGetProperty("media", out var media) ||
                !media.TryGetProperty("transcodings", out var transcodings) ||
                transcodings.ValueKind != JsonValueKind.Array)
                throw new InvalidOperationException("SoundCloud не предоставил доступный аудиопоток.");

            var authorization = ReadString(track, "track_authorization");
            var ordered = transcodings.EnumerateArray().Where(IsPlayableSoundCloudTranscoding)
                .OrderBy(t => ReadString(t.GetProperty("format"), "protocol") == "progressive" ? 0 : 1).ToList();
            foreach (var transcoding in ordered)
            {
                var endpoint = ReadString(transcoding, "url");
                if (string.IsNullOrWhiteSpace(endpoint)) continue;
                var separator = endpoint.Contains('?') ? "&" : "?";
                var resolveUrl = endpoint + separator + "client_id=" + Uri.EscapeDataString(clientId);
                if (!string.IsNullOrWhiteSpace(authorization))
                    resolveUrl += "&track_authorization=" + Uri.EscapeDataString(authorization);
                try
                {
                    using var streamResponse = await Http.GetAsync(resolveUrl);
                    if ((int)streamResponse.StatusCode is 401 or 403) break;
                    if (!streamResponse.IsSuccessStatusCode) continue;
                    using var streamJson = JsonDocument.Parse(await streamResponse.Content.ReadAsStringAsync());
                    var streamUrl = ReadString(streamJson.RootElement, "url");
                    if (string.IsNullOrWhiteSpace(streamUrl) ||
                        streamUrl.Contains("/preview/", StringComparison.OrdinalIgnoreCase) ||
                        streamUrl.Contains("cf-preview-media", StringComparison.OrdinalIgnoreCase) ||
                        streamUrl.Contains("cbc-encrypted", StringComparison.OrdinalIgnoreCase))
                        continue;
                    return streamUrl;
                }
                catch { }
            }
            if (attempt == 0) continue;
            throw new InvalidOperationException("SoundCloud не вернул доступный полный аудиопоток для этого трека.");
        }
        throw new InvalidOperationException("Не удалось обновить доступ SoundCloud. Попробуй ещё раз.");
    }

    Button MakeYandexSettingsButton()
    {
        var button = MakeButton(string.IsNullOrWhiteSpace(YandexToken) ? "Подключить Яндекс Музыку · свой токен" : "Яндекс Музыка · токен подключён ⚙", "#252637");
        button.Clicked += async (_, _) => await ConfigureYandexTokenAsync();
        return button;
    }

    Button MakeJamendoSettingsButton()
    {
        var button = MakeButton(string.IsNullOrWhiteSpace(JamendoClientId) ? "Подключить Jamendo · Client ID" : "Jamendo · API подключён ⚙", "#252637");
        button.Clicked += async (_, _) => await ConfigureJamendoAsync();
        return button;
    }

    async Task ConfigureJamendoAsync()
    {
        var register = MakeButton("Открыть портал разработчика Jamendo", "#252637");
        register.Clicked += async (_, _) => await Launcher.Default.OpenAsync("https://devportal.jamendo.com/");
        var entry = new Entry
        {
            Placeholder = "Вставь свой Jamendo Client ID",
            Text = JamendoClientId,
            TextColor = Colors.White,
            PlaceholderColor = Color.FromArgb("#77798B"),
            BackgroundColor = Color.FromArgb("#171824")
        };
        var status = new Label
        {
            Text = "Client ID создаётся бесплатно в портале разработчика. Он хранится только на этом устройстве.",
            TextColor = Color.FromArgb("#B8B7C5"),
            FontSize = 12
        };
        var save = MakeButton("Проверить и сохранить", "#7667F5");
        var remove = MakeButton("Отключить Jamendo", "#252637");
        var close = MakeButton("Закрыть", "#20212B");
        var page = new ContentPage
        {
            Title = "Jamendo",
            BackgroundColor = Color.FromArgb("#090A10"),
            Content = new VerticalStackLayout
            {
                Padding = 22,
                Spacing = 14,
                Children =
                {
                    new Label { Text = "Подключение Jamendo", FontSize = 23, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                    new Label { Text = "Jamendo добавляет независимых исполнителей, редкие релизы и музыку разных жанров. Для поиска и прослушивания нужен личный Client ID.", TextColor = Color.FromArgb("#B8B7C5"), FontSize = 12 },
                    register,
                    entry,
                    status,
                    save,
                    remove,
                    close
                }
            }
        };
        save.Clicked += async (_, _) =>
        {
            var clientId = entry.Text?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(clientId))
            {
                status.Text = "Сначала вставь Client ID.";
                return;
            }
            save.IsEnabled = false;
            status.Text = "Проверяем доступ к API…";
            try
            {
                var testUrl = "https://api.jamendo.com/v3.0/tracks/?client_id=" + Uri.EscapeDataString(clientId) + "&format=json&limit=1&search=music";
                using var response = await Http.GetAsync(testUrl);
                response.EnsureSuccessStatusCode();
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                if (!json.RootElement.TryGetProperty("headers", out var headers) ||
                    ReadString(headers, "status") != "success")
                {
                    status.Text = "Jamendo не подтвердил Client ID. Проверь значение в портале.";
                    return;
                }
                JamendoClientId = clientId;
                Preferences.Default.Set("jamendo_client_id", clientId);
                status.Text = "Подключено! Теперь поиск Nocturne будет включать Jamendo.";
                await DisplayAlert("Jamendo", "API подключён. Можно искать и слушать доступные треки.", "OK");
            }
            catch (Exception ex)
            {
                status.Text = "Не удалось проверить Client ID: " + ex.Message;
            }
            finally { save.IsEnabled = true; }
        };
        remove.Clicked += async (_, _) =>
        {
            JamendoClientId = "";
            Preferences.Default.Remove("jamendo_client_id");
            status.Text = "Jamendo отключён.";
            await DisplayAlert("Jamendo", "Client ID удалён с этого устройства.", "OK");
        };
        close.Clicked += async (_, _) => await Navigation.PopModalAsync();
        await Navigation.PushModalAsync(page);
    }

    async Task ConfigureYandexTokenAsync()
    {
        var tokenEntry = new Entry
        {
            Placeholder = "Вставь свой OAuth-токен",
            IsPassword = true,
            TextColor = Colors.White,
            PlaceholderColor = Color.FromArgb("#77798B"),
            BackgroundColor = Color.FromArgb("#171824")
        };
        var info = new Label
        {
            Text = "Подключи свой аккаунт Яндекса. Токен будет храниться только на этом устройстве в защищённом хранилище Android. Никому не отправляй его и не вставляй в публичные чаты.",
            TextColor = Color.FromArgb("#B8B7C5"),
            FontSize = 12
        };
        var guide = new Label
        {
            Text = "КАК ПОЛУЧИТЬ ТОКЕН\\n1. Открой инструкцию Яндекса по получению OAuth-токена.\\n2. Создай OAuth-приложение и выполни шаги на странице Яндекса.\\n3. Скопируй полученный access_token.\\n4. Вернись сюда, вставь токен и нажми «Проверить и сохранить».\\n\\nВажно: музыкальный API Яндекса не является публичным стабильным API. Даже корректный OAuth-токен может не получить нужный доступ.",
            TextColor = Color.FromArgb("#D0CEDA"),
            FontSize = 12
        };
        var createOAuth = MakeButton("1 · Создать OAuth-приложение", "#252637");
        var docsOAuth = MakeButton("Инструкция Яндекса по токенам", "#20212B");
        createOAuth.Clicked += async (_, _) => await Launcher.OpenAsync("https://oauth.yandex.ru/client/new/");
        docsOAuth.Clicked += async (_, _) => await Launcher.OpenAsync("https://yandex.ru/dev/id/doc/ru/tokens/debug-token");
        var status = new Label { Text = string.IsNullOrWhiteSpace(YandexToken) ? "Не подключено" : "Токен сохранён на этом устройстве", TextColor = Color.FromArgb("#A99FFF"), FontSize = 11 };
        var save = MakeButton("Проверить и сохранить", "#7667F5");
        var remove = MakeButton("Удалить токен", "#252637");
        var cancel = MakeButton("Закрыть", "#20212B");
        var page = new ContentPage
        {
            Title = "Яндекс Музыка",
            BackgroundColor = Color.FromArgb("#090A10"),
            Content = new VerticalStackLayout
            {
                Padding = 22,
                Spacing = 16,
                Children =
                {
                    new Label { Text = "Подключение Яндекс Музыки", FontSize = 23, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                    info, guide, createOAuth, docsOAuth, tokenEntry, status, save, remove, cancel
                }
            }
        };
        save.Clicked += async (_, _) =>
        {
            var token = tokenEntry.Text?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(token)) { status.Text = "Сначала вставь OAuth-токен."; return; }
            save.IsEnabled = false;
            status.Text = "Проверяем токен…";
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.music.yandex.net/account/status");
                request.Headers.TryAddWithoutValidation("Authorization", "OAuth " + token);
                request.Headers.TryAddWithoutValidation("X-Yandex-Music-Client", "YandexMusicAndroid/24023621");
                request.Headers.TryAddWithoutValidation("User-Agent", "NocturneMusic/1.0");
                using var response = await Http.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    status.Text = "Токен не принят (HTTP " + (int)response.StatusCode + "). Проверь его и попробуй снова.";
                    return;
                }
                await SecureStorage.Default.SetAsync("yandex_token", token);
                YandexToken = token;
                status.Text = "Подключено! Токен сохранён на устройстве.";
                await DisplayAlert("Яндекс Музыка", "Токен проверен и сохранён. Теперь поиск будет учитывать Яндекс Музыку.", "Отлично");
                await Navigation.PopModalAsync();
            }
            catch (Exception ex) { status.Text = "Не удалось проверить токен: " + ex.Message; }
            finally { save.IsEnabled = true; }
        };
        remove.Clicked += async (_, _) =>
        {
            SecureStorage.Default.Remove("yandex_token");
            YandexToken = "";
            status.Text = "Токен удалён с устройства.";
            tokenEntry.Text = "";
            await DisplayAlert("Яндекс Музыка", "Локальный токен удалён.", "OK");
            await Navigation.PopModalAsync();
        };
        cancel.Clicked += async (_, _) => await Navigation.PopModalAsync();
        await Navigation.PushModalAsync(page);
    }

    async Task SearchYouTubeMusicAsync(string query, List<OnlineTrack> found, List<string> errors)
    {
        var tasks = new[] { "RU", "KZ" }.Select(async country =>
        {
            try
            {
                var requestBody = JsonSerializer.Serialize(new
                {
                    context = new
                    {
                        client = new
                        {
                            clientName = "WEB_REMIX",
                            clientVersion = "1.20261001.01.00",
                            hl = "ru",
                            gl = country
                        }
                    },
                    query,
                    paramsValue = "EgWKAQIIAWoOEAMQBBAJEAoQBRAQEBU="
                }).Replace("\"paramsValue\"", "\"params\"");
                using var request = new HttpRequestMessage(HttpMethod.Post, "https://music.youtube.com/youtubei/v1/search?prettyPrint=false")
                {
                    Content = new StringContent(requestBody, System.Text.Encoding.UTF8, "application/json")
                };
                request.Headers.TryAddWithoutValidation("X-YouTube-Client-Name", "67");
                request.Headers.TryAddWithoutValidation("X-YouTube-Client-Version", "1.20261001.01.00");
                request.Headers.TryAddWithoutValidation("Origin", "https://music.youtube.com");
                request.Headers.TryAddWithoutValidation("Referer", "https://music.youtube.com/");
                request.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131.0.0.0 Safari/537.36");
                using var response = await Http.SendAsync(request);
                response.EnsureSuccessStatusCode();
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                foreach (var renderer in FindMusicRenderers(json.RootElement))
                {
                    var columns = renderer.TryGetProperty("flexColumns", out var flexColumns) && flexColumns.ValueKind == JsonValueKind.Array
                        ? flexColumns.EnumerateArray().ToList()
                        : new List<JsonElement>();
                    if (columns.Count == 0) continue;
                    var titleParts = CollectRendererText(columns[0]);
                    var title = titleParts.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? "";
                    if (string.IsNullOrWhiteSpace(title)) continue;
                    var artist = columns.Count > 1
                        ? CollectRendererText(columns[1]).Where(s => !string.IsNullOrWhiteSpace(s) && s != "•" && !s.Contains("views", StringComparison.OrdinalIgnoreCase)).Take(2).Aggregate("", (a, b) => string.IsNullOrEmpty(a) ? b : a + ", " + b)
                        : "YouTube Music";
                    var videoId = FindStringProperty(renderer, "videoId");
                    if (string.IsNullOrWhiteSpace(videoId)) continue;
                    var artworkUrl = FindMusicThumbnail(renderer);
                    var externalUrl = "https://music.youtube.com/watch?v=" + Uri.EscapeDataString(videoId);
                    lock (found)
                        found.Add(new OnlineTrack("youtube-music:" + videoId, title, string.IsNullOrWhiteSpace(artist) ? "YouTube Music" : artist, artworkUrl, "", "YouTube Music · открыть трек", "", externalUrl, false));
                }
            }
            catch
            {
                lock (errors) errors.Add("YouTube Music " + country);
            }
        });
        await Task.WhenAll(tasks);
    }

    static IEnumerable<JsonElement> FindMusicRenderers(JsonElement node)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in node.EnumerateObject())
            {
                if (property.Name == "musicResponsiveListItemRenderer" && property.Value.ValueKind == JsonValueKind.Object)
                    yield return property.Value;
                foreach (var nested in FindMusicRenderers(property.Value))
                    yield return nested;
            }
        }
        else if (node.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in node.EnumerateArray())
                foreach (var nested in FindMusicRenderers(item))
                    yield return nested;
        }
    }

    static List<string> CollectRendererText(JsonElement node)
    {
        var values = new List<string>();
        CollectRendererTextCore(node, values);
        return values.Distinct(StringComparer.Ordinal).ToList();
    }

    static void CollectRendererTextCore(JsonElement node, List<string> values)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in node.EnumerateObject())
            {
                if ((property.Name == "text" || property.Name == "simpleText") && property.Value.ValueKind == JsonValueKind.String)
                {
                    var value = property.Value.GetString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(value)) values.Add(value);
                }
                else CollectRendererTextCore(property.Value, values);
            }
        }
        else if (node.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in node.EnumerateArray()) CollectRendererTextCore(item, values);
        }
    }

    static string FindStringProperty(JsonElement node, string propertyName)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in node.EnumerateObject())
            {
                if (property.Name == propertyName && property.Value.ValueKind == JsonValueKind.String)
                {
                    var value = property.Value.GetString();
                    if (!string.IsNullOrWhiteSpace(value)) return value;
                }
                var nested = FindStringProperty(property.Value, propertyName);
                if (!string.IsNullOrWhiteSpace(nested)) return nested;
            }
        }
        else if (node.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in node.EnumerateArray())
            {
                var nested = FindStringProperty(item, propertyName);
                if (!string.IsNullOrWhiteSpace(nested)) return nested;
            }
        }
        return "";
    }

    static string FindMusicThumbnail(JsonElement node)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in node.EnumerateObject())
            {
                if (property.Name == "thumbnails" && property.Value.ValueKind == JsonValueKind.Array)
                {
                    var urls = property.Value.EnumerateArray()
                        .Select(item => item.ValueKind == JsonValueKind.Object && item.TryGetProperty("url", out var url) ? url.GetString() : null)
                        .Where(url => !string.IsNullOrWhiteSpace(url)).ToList();
                    if (urls.Count > 0) return urls[^1]!;
                }
                var nested = FindMusicThumbnail(property.Value);
                if (!string.IsNullOrWhiteSpace(nested)) return nested;
            }
        }
        else if (node.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in node.EnumerateArray())
            {
                var nested = FindMusicThumbnail(item);
                if (!string.IsNullOrWhiteSpace(nested)) return nested;
            }
        }
        return "";
    }

    async Task SearchYandexAsync(string query, List<OnlineTrack> found, List<string> errors)
    {
        try
        {
            var url = "https://api.music.yandex.net/search?text=" + Uri.EscapeDataString(query) + "&type=track&page=0&nocorrect=true";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("Authorization", "OAuth " + YandexToken);
            request.Headers.TryAddWithoutValidation("X-Yandex-Music-Client", "YandexMusicAndroid/24023621");
            request.Headers.TryAddWithoutValidation("User-Agent", "NocturneMusic/1.0");
            using var response = await Http.SendAsync(request);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (!json.RootElement.TryGetProperty("result", out var result) ||
                !result.TryGetProperty("tracks", out var tracksNode) ||
                !tracksNode.TryGetProperty("results", out var data) ||
                data.ValueKind != JsonValueKind.Array) return;

            foreach (var item in data.EnumerateArray())
            {
                var id = item.TryGetProperty("id", out var idValue) ? idValue.ToString() : "";
                var name = ReadString(item, "title");
                var artist = "Неизвестный исполнитель";
                if (item.TryGetProperty("artists", out var artists) && artists.ValueKind == JsonValueKind.Array)
                    artist = string.Join(", ", artists.EnumerateArray().Select(a => ReadString(a, "name")).Where(n => !string.IsNullOrWhiteSpace(n)));
                var coverUri = ReadString(item, "coverUri");
                var cover = string.IsNullOrWhiteSpace(coverUri) ? "" : (coverUri.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? coverUri.Replace("%%", "400x400") : "https://" + coverUri.Replace("%%", "400x400").TrimStart('/'));
                if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(name))
                    lock (found) found.Add(new OnlineTrack("yandex:" + id, name, artist, cover, "", "Яндекс Музыка · воспроизведение по доступу", "", "https://music.yandex.ru/track/" + Uri.EscapeDataString(id), true));
            }
        }
        catch { lock (errors) errors.Add("Яндекс Музыка"); }
    }

    async Task<string> ResolveYandexStreamUrlAsync(string trackKey)
    {
        var trackId = trackKey.StartsWith("yandex:", StringComparison.Ordinal) ? trackKey.Substring("yandex:".Length) : trackKey;
        if (string.IsNullOrWhiteSpace(trackId)) throw new InvalidOperationException("Не удалось определить ID трека.");
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.music.yandex.net/tracks/" + Uri.EscapeDataString(trackId) + "/download-info?from=web-main&external-domain=music.yandex.ru&overloading=false");
        request.Headers.TryAddWithoutValidation("Authorization", "OAuth " + YandexToken);
        request.Headers.TryAddWithoutValidation("X-Yandex-Music-Client", "YandexMusicAndroid/24023621");
        request.Headers.TryAddWithoutValidation("User-Agent", "NocturneMusic/1.0");
        using var response = await Http.SendAsync(request);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        JsonElement variants = default;
        var root = json.RootElement;
        if (root.ValueKind == JsonValueKind.Array) variants = root;
        else if (root.TryGetProperty("result", out var result))
        {
            if (result.ValueKind == JsonValueKind.Array) variants = result;
            else if (result.ValueKind == JsonValueKind.Object && result.TryGetProperty("downloadInfo", out var nested) && nested.ValueKind == JsonValueKind.Array) variants = nested;
        }
        if (variants.ValueKind != JsonValueKind.Array) throw new InvalidOperationException("Яндекс Музыка не вернула варианты аудио для этого трека.");
        JsonElement selected = default;
        var bestBitrate = -1;
        foreach (var variant in variants.EnumerateArray())
        {
            if (!string.Equals(ReadString(variant, "codec"), "mp3", StringComparison.OrdinalIgnoreCase)) continue;
            if (variant.TryGetProperty("preview", out var preview) && preview.ValueKind == JsonValueKind.True) continue;
            var bitrate = variant.TryGetProperty("bitrateInKbps", out var bitrateNode) && bitrateNode.TryGetInt32(out var b) ? b : 0;
            if (bitrate > bestBitrate) { selected = variant; bestBitrate = bitrate; }
        }
        if (selected.ValueKind != JsonValueKind.Object) throw new InvalidOperationException("Полная версия трека недоступна этому аккаунту. Возможно, нужна активная подписка Яндекс Плюс.");
        var infoUrl = ReadString(selected, "downloadInfoUrl");
        if (!Uri.TryCreate(infoUrl, UriKind.Absolute, out _)) throw new InvalidOperationException("Яндекс Музыка не вернула ссылку на аудио.");
        using var infoResponse = await Http.GetAsync(infoUrl);
        infoResponse.EnsureSuccessStatusCode();
        var xml = XDocument.Parse(await infoResponse.Content.ReadAsStringAsync());
        var host = xml.Root?.Element("host")?.Value;
        var path = xml.Root?.Element("path")?.Value;
        var ts = xml.Root?.Element("ts")?.Value;
        var salt = xml.Root?.Element("s")?.Value;
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(ts) || string.IsNullOrWhiteSpace(salt))
            throw new InvalidOperationException("Не удалось получить параметры аудиопотока Яндекс Музыки.");
        var signatureInput = "XGRlBW9FXlekgbPrRHuSiA" + path.TrimStart('/') + salt;
        var signature = Convert.ToHexString(MD5.HashData(System.Text.Encoding.UTF8.GetBytes(signatureInput))).ToLowerInvariant();
        return "https://" + host + "/get-mp3/" + signature + "/" + ts + path;
    }

    static string NormalizeTrackText(string value) =>
        string.Concat(value.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    static string ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

    async Task DownloadTrack(OnlineTrack track)
    {
        string? partialPath = null;
        try
        {
            if (!track.OfflineAllowed || !track.Id.StartsWith("nocturne:", StringComparison.Ordinal))
            {
                await DisplayAlert("Офлайн недоступен", "Этот источник не предоставил разрешение на сохранение файла в библиотеке Nocturne.", "OK");
                return;
            }
            if (string.IsNullOrWhiteSpace(track.StreamUrl))
                throw new InvalidOperationException("Сервер не вернул адрес файла.");

            searchStatus.Text = $"Скачиваем: {track.Title}";
            var safeId = string.Concat(track.Id.Where(char.IsLetterOrDigit));
            using var response = await Http.GetAsync(track.StreamUrl, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();
            var mediaType = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant() ?? "";
            var extension = mediaType switch
            {
                "audio/mpeg" => ".mp3",
                "audio/mp4" => ".m4a",
                "audio/aac" => ".aac",
                "audio/ogg" => ".ogg",
                "audio/flac" => ".flac",
                "audio/wav" or "audio/x-wav" => ".wav",
                _ => ".audio"
            };
            var path = Path.Combine(FileSystem.AppDataDirectory, $"nocturne-{safeId}{extension}");
            partialPath = path + ".part";
            if (!File.Exists(path))
            {
                await using var input = await response.Content.ReadAsStreamAsync();
                await using (var output = File.Create(partialPath))
                    await input.CopyToAsync(output);
                if (!File.Exists(partialPath) || new FileInfo(partialPath).Length == 0)
                    throw new InvalidDataException("Сервер вернул пустой аудиофайл.");
                File.Move(partialPath, path, true);
            }
            if (!tracks.Any(t => t.Path == path)) tracks.Add(new Track(track.Title, path));
            SaveLibrary();
            searchStatus.Text = "Трек сохранён для офлайн-прослушивания";
            await DisplayAlert("Готово", $"«{track.Title}» добавлен в твою музыку и теперь доступен без интернета.", "OK");
        }
        catch (Exception ex)
        {
            if (partialPath is not null && File.Exists(partialPath))
                try { File.Delete(partialPath); } catch { }
            searchStatus.Text = "Не удалось скачать трек";
            await DisplayAlert("Ошибка загрузки", ex.Message, "OK");
        }
    }

    async void PlayOnline(OnlineTrack track)
    {
        if (!track.CanDownload && !track.Id.StartsWith("soundcloud:", StringComparison.Ordinal) && !track.Id.StartsWith("jamendo:", StringComparison.Ordinal) && !track.Id.StartsWith("youtube-music:", StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(track.ExternalUrl))
        {
            try { await Launcher.Default.OpenAsync(track.ExternalUrl); }
            catch (Exception ex) { await DisplayAlert("Не удалось открыть источник", ex.Message, "OK"); }
            return;
        }
        if (track.Id.StartsWith("youtube-music:", StringComparison.Ordinal))
        {
            await ShowYouTubePlayerAsync(track);
            return;
        }
        string streamUrl;
        try
        {
            streamUrl = track.Id.StartsWith("yandex:", StringComparison.Ordinal)
                ? await ResolveYandexStreamUrlAsync(track.Id)
                : track.Id.StartsWith("soundcloud:", StringComparison.Ordinal)
                    ? await ResolveSoundCloudStreamUrlAsync(track.Id)
                    : (!string.IsNullOrWhiteSpace(track.StreamUrl) ? track.StreamUrl : $"{AudiusApi}/tracks/{Uri.EscapeDataString(track.Id)}/stream");
        }
        catch (Exception ex)
        {
            var sourceName = track.Id.StartsWith("yandex:", StringComparison.Ordinal) ? "Яндекс Музыка" : track.SourceLabel;
            var openExternal = await DisplayAlert(sourceName, ex.Message + "\n\nОткрыть страницу источника?", "Открыть", "Отмена");
            if (openExternal && !string.IsNullOrWhiteSpace(track.ExternalUrl))
                try { await Launcher.Default.OpenAsync(track.ExternalUrl); } catch { }
            return;
        }
#if ANDROID
        try
        {
            Stop();
            currentOnlineTrack = track;
            playbackCompleted = false;
            var activePlayer = new MediaPlayer();
            player = activePlayer;
            activePlayer.SetDataSource(streamUrl);
            activePlayer.Prepared += (_, _) => MainThread.BeginInvokeOnMainThread(() =>
            {
                if (ReferenceEquals(player, activePlayer)) activePlayer.Start();
            });
            activePlayer.Completion += (_, _) => MainThread.BeginInvokeOnMainThread(() =>
            {
                if (ReferenceEquals(player, activePlayer)) playbackCompleted = true;
            });
            activePlayer.Error += (_, args) => MainThread.BeginInvokeOnMainThread(async () =>
            {
                if (ReferenceEquals(player, activePlayer))
                    await DisplayAlert("Ошибка воспроизведения", $"Не удалось продолжить «{track.Title}». Проверь подключение или открой трек в Яндекс Музыке.", "OK");
            });
            activePlayer.PrepareAsync();
            SetNowPlaying($"{track.Title} — {track.Artist}");
            currentTrackTitle = track.Title;
            currentTrackArtist = track.Artist;
            currentTrackKey = track.Id;
            currentShareUrl = track.Id.StartsWith("yandex:", StringComparison.Ordinal) || track.Id.StartsWith("soundcloud:", StringComparison.Ordinal) || track.Id.StartsWith("jamendo:", StringComparison.Ordinal)
                ? track.ExternalUrl
                : (string.IsNullOrWhiteSpace(track.Permalink) ? "" : "https://audius.co" + track.Permalink);
            artwork.Source = Uri.TryCreate(track.ArtworkUrl, UriKind.Absolute, out var artUri) ? ImageSource.FromUri(artUri) : null;
            if (!string.IsNullOrWhiteSpace(track.ArtworkUrl)) _ = ApplyAdaptiveAccentAsync(track.ArtworkUrl);
            UpdateFavoriteButton();
        }
        catch (Exception ex) { MainThread.BeginInvokeOnMainThread(async () => await DisplayAlert("Ошибка воспроизведения", ex.Message, "OK")); }
#else
        SetNowPlaying(track.Title);
#endif
    }

    async Task ShowYouTubePlayerAsync(OnlineTrack track)
    {
        var videoId = track.Id.Substring("youtube-music:".Length);
        if (string.IsNullOrWhiteSpace(videoId) || videoId.Any(ch => !char.IsLetterOrDigit(ch) && ch != '_' && ch != '-'))
        {
            await DisplayAlert("YouTube Music", "Не удалось определить ID видео.", "OK");
            return;
        }

        var close = MakeButton("Закрыть плеер", "#252637");
        close.Clicked += async (_, _) => await Navigation.PopModalAsync();
        var heading = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 10,
            Children =
            {
                new Label { Text = track.Artist, FontSize = 12, TextColor = Color.FromArgb("#A99FFF"), VerticalTextAlignment = TextAlignment.Center },
                close
            }
        };
        Grid.SetColumn(close, 1);
        var playerWebView = new WebView
        {
            Source = new HtmlWebViewSource
            {
                BaseUrl = "https://www.youtube.com",
                Html = "<!doctype html><html><head><meta name='viewport' content='width=device-width,initial-scale=1,maximum-scale=1'></head><body style='margin:0;background:#090a10;display:flex;align-items:center;min-height:100vh'><iframe style='width:100%;aspect-ratio:16/9;border:0' src='https://www.youtube.com/embed/" + videoId + "?autoplay=1&playsinline=1&enablejsapi=1&origin=https%3A%2F%2Fwww.youtube.com' title='YouTube player' allow='accelerometer; autoplay; clipboard-write; encrypted-media; gyroscope; picture-in-picture; web-share' allowfullscreen></iframe></body></html>"
            }
        };
        var page = new ContentPage
        {
            Title = "YouTube Music",
            BackgroundColor = Color.FromArgb("#090A10"),
            Content = new Grid
            {
                Padding = new Thickness(14, 18),
                RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
                Children =
                {
                    new Label { Text = track.Title, FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, LineBreakMode = LineBreakMode.TailTruncation },
                    heading,
                    playerWebView
                }
            }
        };
        Grid.SetRow(heading, 1);
        Grid.SetRow(playerWebView, 2);
        await Navigation.PushModalAsync(page);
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
            SetNowPlaying(track.Name);
            currentTrackTitle = track.Name;
            currentTrackArtist = "";
            currentTrackKey = track.Path;
            currentOnlineTrack = null;
            playbackCompleted = false;
            currentShareUrl = "";
            artwork.Source = null;
            UpdateFavoriteButton();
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
        playbackCompleted = false;
        currentOnlineTrack = null;
#endif
        SetNowPlaying("Ничего не играет");
        currentTrackKey = "";
        currentTrackTitle = "";
        currentTrackArtist = "";
        currentShareUrl = "";
        artwork.Source = null;
        UpdateFavoriteButton();
    }

    async Task ShowLyricsAsync()
    {
        if (string.IsNullOrWhiteSpace(currentTrackTitle))
        {
            await DisplayAlert("Текст песни", "Сначала включи песню.", "OK");
            return;
        }
        try
        {
            var url = "https://lrclib.net/api/get?track_name=" + Uri.EscapeDataString(currentTrackTitle) + "&artist_name=" + Uri.EscapeDataString(currentTrackArtist);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("User-Agent", "NocturneMusic/0.3.0 (Android music player)");
            using var response = await Http.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                await DisplayAlert("Текст песни", "Для этого трека текст пока не найден.", "OK");
                return;
            }
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var lyrics = ReadString(json.RootElement, "syncedLyrics");
            if (string.IsNullOrWhiteSpace(lyrics)) lyrics = ReadString(json.RootElement, "plainLyrics");
            if (string.IsNullOrWhiteSpace(lyrics))
            {
                await DisplayAlert("Текст песни", "Для этого трека текст пока не найден.", "OK");
                return;
            }
            var close = MakeButton("Закрыть", "#514A82");
            close.Clicked += async (_, _) => await Navigation.PopModalAsync();
            await Navigation.PushModalAsync(new ContentPage
            {
                Title = "Текст песни",
                BackgroundColor = Color.FromArgb("#090A10"),
                Content = new ScrollView { Content = new VerticalStackLayout
                {
                    Padding = 20,
                    Spacing = 14,
                    Children =
                    {
                        new Label { Text = currentTrackTitle + (string.IsNullOrWhiteSpace(currentTrackArtist) ? "" : "\\n" + currentTrackArtist), TextColor = Colors.White, FontSize = 22, FontAttributes = FontAttributes.Bold },
                        new Editor { Text = lyrics, IsReadOnly = true, AutoSize = EditorAutoSizeOption.TextChanges, BackgroundColor = Color.FromArgb("#151621"), TextColor = Color.FromArgb("#E8E6F2"), FontSize = 15, MinimumHeightRequest = 360 },
                        close
                    }
                }}
            });
        }
        catch (Exception ex)
        {
            await DisplayAlert("Текст песни", "Не удалось загрузить текст: " + ex.Message, "OK");
        }
    }

    void TogglePlayback()
    {
#if ANDROID
        try
        {
            if (player == null) { PlaySelected(); return; }
            if (playbackCompleted && currentOnlineTrack is OnlineTrack onlineTrack)
            {
                playbackCompleted = false;
                PlayOnline(onlineTrack);
                return;
            }
            if (player.IsPlaying) player.Pause();
            else player.Start();
        }
        catch { }
#else
        PlaySelected();
#endif
    }

    async Task ShowFullPlayerAsync()
    {
        var cover = new Microsoft.Maui.Controls.Image
        {
            Source = artwork.Source,
            Aspect = Aspect.AspectFill,
            HeightRequest = 310,
            WidthRequest = 310,
            HorizontalOptions = LayoutOptions.Center
        };
        var coverFrame = new Border
        {
            Stroke = adaptiveAccent, StrokeThickness = 1,
            BackgroundColor = Color.FromArgb("#171824"),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 26 },
            Padding = 8, Content = cover, HorizontalOptions = LayoutOptions.Center
        };
        var title = new Label
        {
            Text = string.IsNullOrWhiteSpace(currentTrackTitle) ? "Ничего не играет" : currentTrackTitle,
            FontSize = 23, FontAttributes = FontAttributes.Bold, TextColor = Colors.White,
            HorizontalTextAlignment = TextAlignment.Center, LineBreakMode = LineBreakMode.TailTruncation
        };
        var artist = new Label
        {
            Text = string.IsNullOrWhiteSpace(currentTrackArtist) ? "NOCTURNE • YOUR NIGHT" : currentTrackArtist,
            FontSize = 13, TextColor = Color.FromArgb("#B6A9E8"), HorizontalTextAlignment = TextAlignment.Center
        };
        var playButton = MakeButton("▶  Воспроизвести", "#514A82");
        playButton.Clicked += (_, _) => TogglePlayback();
        var stopButton = MakeButton("■  Стоп", "#252637");
        stopButton.Clicked += (_, _) => Stop();
        var controls = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 10, Children = { playButton, stopButton }
        };
        Grid.SetColumn(stopButton, 1);
        var lyrics = MakeButton("♫  Текст песни", "#252637");
        lyrics.Clicked += async (_, _) => await ShowLyricsAsync();
        var favorite = MakeButton(favorites.Contains(currentTrackKey) ? "♥  В избранном" : "♡  В избранное", "#252637");
        favorite.Clicked += (_, _) => { ToggleFavorite(); favorite.Text = favoriteButton.Text; };
        var close = MakeButton("⌄", "#252637");
        close.Clicked += async (_, _) => await Navigation.PopModalAsync();
        var playerHeader = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, Children =
        {
            new Label { Text = "NOW PLAYING", FontSize = 10, CharacterSpacing = 2.4, TextColor = Color.FromArgb("#B7AFFF"), VerticalTextAlignment = TextAlignment.Center },
            close
        }};
        var playerContent = new ScrollView { Content = new VerticalStackLayout
        {
            Spacing = 22, Padding = new Thickness(0, 18, 0, 0), VerticalOptions = LayoutOptions.Center,
            Children =
            {
                coverFrame,
                new VerticalStackLayout { Spacing = 7, Children = { title, artist } },
                new BoxView { HeightRequest = 2, BackgroundColor = Color.FromArgb("#3B354F"), Margin = new Thickness(8, 0) },
                controls, favorite, lyrics,
                new Label { Text = "Ночь звучит по-своему.", FontSize = 11, TextColor = Color.FromArgb("#77758B"), HorizontalTextAlignment = TextAlignment.Center }
            }
        }};
        var page = new ContentPage
        {
            Background = new LinearGradientBrush(new GradientStopCollection
            {
                new GradientStop(Color.FromArgb("#1C1B29"), 0),
                new GradientStop(Color.FromArgb("#0B0C14"), 0.55f),
                new GradientStop(Color.FromArgb("#08090D"), 1)
            }, new Point(0,0), new Point(0,1)),
            Content = new Grid
            {
                Padding = new Thickness(22, 18, 22, 28),
                RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
                Children = { playerHeader, playerContent }
            }
        };
        Grid.SetRow(playerContent, 1);
        await Navigation.PushModalAsync(page);
    }

    void ToggleFavorite()
    {
        if (string.IsNullOrWhiteSpace(currentTrackKey)) return;
        if (!favorites.Add(currentTrackKey))
        {
            favorites.Remove(currentTrackKey);
            var existing = favoriteTracks.FirstOrDefault(x => x.Key == currentTrackKey);
            if (existing is not null) favoriteTracks.Remove(existing);
        }
        else
        {
            favoriteTracks.Insert(0, new FavoriteItem(currentTrackKey,
                string.IsNullOrWhiteSpace(currentTrackTitle) ? nowPlaying.Text : currentTrackTitle,
                string.IsNullOrWhiteSpace(currentTrackArtist) ? "Твоя музыка" : currentTrackArtist));
        }
        SaveFavorites();
        UpdateFavoriteButton();
    }

    void RemoveFavorite(string key)
    {
        favorites.Remove(key);
        var item = favoriteTracks.FirstOrDefault(x => x.Key == key);
        if (item is not null) favoriteTracks.Remove(item);
        SaveFavorites();
        UpdateFavoriteButton();
    }

    void SaveFavorites()
    {
        Preferences.Default.Set("favorites", JsonSerializer.Serialize(favoriteTracks.ToList()));
        Preferences.Default.Set("favorite_keys", string.Join("|", favorites));
    }

    void LoadFavorites()
    {
        favoriteTracks.Clear();
        favorites.Clear();
        var savedFavorites = Preferences.Default.Get("favorites", "");
        if (savedFavorites.TrimStart().StartsWith("[", StringComparison.Ordinal))
        {
            try
            {
                var items = JsonSerializer.Deserialize<List<FavoriteItem>>(savedFavorites);
                if (items is not null)
                    foreach (var item in items)
                    {
                        if (string.IsNullOrWhiteSpace(item.Key)) continue;
                        favoriteTracks.Add(item);
                        favorites.Add(item.Key);
                    }
            }
            catch { }
        }
        else
        {
            foreach (var key in savedFavorites.Split('|', StringSplitOptions.RemoveEmptyEntries))
                favorites.Add(key);
        }
        foreach (var key in Preferences.Default.Get("favorite_keys", "").Split('|', StringSplitOptions.RemoveEmptyEntries))
            favorites.Add(key);
        foreach (var key in favorites.ToArray())
            if (!favoriteTracks.Any(x => x.Key == key))
                favoriteTracks.Add(new FavoriteItem(key, key, "Сохранено ранее"));
    }

    async Task ApplyAdaptiveAccentAsync(string artworkUrl)
    {
#if ANDROID
        try
        {
            var bytes = await Http.GetByteArrayAsync(artworkUrl);
            using var bitmap = Android.Graphics.BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length);
            if (bitmap == null) return;
            long red = 0, green = 0, blue = 0, count = 0;
            var stepX = Math.Max(1, bitmap.Width / 24);
            var stepY = Math.Max(1, bitmap.Height / 24);
            for (var y = 0; y < bitmap.Height; y += stepY)
                for (var x = 0; x < bitmap.Width; x += stepX)
                {
                    var pixel = new Android.Graphics.Color(bitmap.GetPixel(x, y));
                    red += pixel.R; green += pixel.G; blue += pixel.B; count++;
                }
            if (count == 0) return;
            var accent = Color.FromRgb((byte)Math.Clamp((int)(red / count), 65, 220),
                (byte)Math.Clamp((int)(green / count), 55, 190),
                (byte)Math.Clamp((int)(blue / count), 90, 235));
            MainThread.BeginInvokeOnMainThread(() =>
            {
                adaptiveAccent = accent;
                moodStatus.TextColor = accent;
                foreach (var bar in visualizerBars) bar.BackgroundColor = accent;
                UpdateFavoriteButton();
            });
        }
        catch { /* Keep the default nocturne violet if artwork cannot be sampled. */ }
#endif
    }

    void UpdateFavoriteButton()
    {
        favoriteButton.Text = favorites.Contains(currentTrackKey) ? "♥  В избранном" : "♡  В избранное";
        favoriteButton.BackgroundColor = favorites.Contains(currentTrackKey) ? Color.FromArgb("#51405E") : adaptiveAccent;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try { YandexToken = await SecureStorage.Default.GetAsync("yandex_token") ?? ""; }
        catch { YandexToken = ""; }
        JamendoClientId = Preferences.Default.Get("jamendo_client_id", "");
        LoadFavorites();
        UpdateFavoriteButton();
    }

    protected override void OnDisappearing() { base.OnDisappearing(); }
    sealed record Track(string Name, string Path);
    sealed record FavoriteItem(string Key, string Title, string Artist);
    sealed record OnlineTrack(string Id, string Title, string Artist, string ArtworkUrl, string Permalink, string SourceLabel, string StreamUrl, string ExternalUrl, bool CanDownload)
    {
        public bool OfflineAllowed => Id.StartsWith("nocturne:", StringComparison.Ordinal);
    }
}
