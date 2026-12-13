using Avalonia.Threading;
using CalypsoMobile.Models;
using CalypsoMobile.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace CalypsoMobile.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly SignalRService _signalRService;
    private readonly DispatcherTimer _timer;
    private readonly MaintenanceService _maintenanceService;

    public bool IsLoginVisible => CurrentScreen == "Login";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowMobileLayout))]
    [NotifyPropertyChangedFor(nameof(ShowDesktopLayout))]
    [NotifyPropertyChangedFor(nameof(ShowBottomNavBar))]
    private bool _isWideScreen;

    public bool ShowMobileLayout => !IsWideScreen && !IsLoginVisible;
    public bool ShowDesktopLayout => IsWideScreen && !IsLoginVisible;

    // Navigation state: "Orders", "Operations", "Activity", "SpareParts", "Documents", "PdfViewer", "Messages"
    [ObservableProperty]
    private string _currentScreen = "Orders";

    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    private string _selectedFilter = "Toate";

    [ObservableProperty]
    private WorkOrder? _selectedOrder;

    [ObservableProperty]
    private WorkOperation? _selectedOperation;

    [ObservableProperty]
    private WorkActivity? _selectedActivity;

    [ObservableProperty]
    private SupportDocument? _selectedDocument;

    [ObservableProperty]
    private bool _showCloseOrderModal;

    [ObservableProperty]
    private string _newNoteText = string.Empty;

    [ObservableProperty]
    private string _newMessageText = string.Empty;

    [ObservableProperty]
    private string _statusBanner = string.Empty;

    [ObservableProperty]
    private bool _showCloseOperationModal;

    [ObservableProperty]
    private bool _showDirectCloseOrderModal;

    [ObservableProperty]
    private string _directCloseOrderWarningMessage = string.Empty;

    private WorkOrder? _orderToCloseDirectly;

    public ObservableCollection<WorkOrder> AllOrders { get; } = new();
    public ObservableCollection<WorkOrder> FilteredOrders { get; } = new();
    public ObservableCollection<ChatMessage> Messages { get; } = new();
    public ObservableCollection<SparePart> SpareParts { get; } = new();
    public ObservableCollection<SupportDocument> SupportDocuments { get; } = new();

    [ObservableProperty]
    private bool _isBusy;

    public MainViewModel()
    {
        CurrentScreen = "Login";
        if (File.Exists(_savedMatricolaPath))
        {
            MatricolaInput = File.ReadAllText(_savedMatricolaPath).Trim();
        }

        _signalRService = new SignalRService();
        _maintenanceService = new MaintenanceService(_signalRService);

        _signalRService.OnStareConexiuneSchimbata += esteConectat =>
            Dispatcher.UIThread.Post(async () =>
            {
                ConnectionDotColor = esteConectat ? "#10B981" : "#EF4444";

                if (esteConectat && CurrentOperator != null)
                {
                    await LoadDataAsync();
                }
            });

        _signalRService.OnStatusSchimbat += status =>
            Dispatcher.UIThread.Post(() => StatusBanner = status);

        _signalRService.OnMesajNouPrimit += (expeditor, mesaj) =>
            Dispatcher.UIThread.Post(() =>
            {
                Messages.Add(new ChatMessage
                {
                    Sender = expeditor,
                    Timestamp = DateTime.Now.ToString("HH:mm"),
                    Text = mesaj,
                    IsMine = false
                });
                StatusBanner = $"Mesaj nou de la {expeditor}";
            });

        _signalRService.OnRezultatComandaPrimit += (tipComanda, rezultat) =>
            Dispatcher.UIThread.Post(() =>
            {
                if (tipComanda != "EXECUTASQL" || rezultat.StartsWith("EROARE_SQL"))
                {
                    StatusBanner = $"[{tipComanda}]: {rezultat}";
                }
            });

        _ = _signalRService.ConectareAsync();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) =>
        {
            if (SelectedActivity is { IsTimerRunning: true })
            {
                SelectedActivity.ElapsedTime = SelectedActivity.ElapsedTime.Add(TimeSpan.FromSeconds(1));
            }
        };
        _timer.Start();
    }

    partial void OnSearchQueryChanged(string value) => ApplyFilter();
    partial void OnSelectedFilterChanged(string value) => ApplyFilter();

    private void ApplyFilter()
    {
        FilteredOrders.Clear();
        var items = AllOrders.Where(o =>
            (SelectedFilter == "Toate" ||
             (SelectedFilter == "Urgente" && o.Priority == "URGENT") ||
             (SelectedFilter == "InLucru" && !o.IsClosed)) &&
            (string.IsNullOrWhiteSpace(SearchQuery) ||
             o.Id.Contains(SearchQuery, StringComparison.OrdinalIgnoreCase) ||
             o.MachineName.Contains(SearchQuery, StringComparison.OrdinalIgnoreCase)));

        foreach (var item in items)
            FilteredOrders.Add(item);
    }

    [RelayCommand]
    private void SetFilter(string filter) => SelectedFilter = filter;

    [RelayCommand]
    private void NavigateTab(string tab)
    {
        ShowCloseOrderModal = false;
        CurrentScreen = tab;
    }

    [RelayCommand]
    private void ClearSparePartsSearch()
    {
        SparePartsSearchText = string.Empty;
    }

    [RelayCommand]
    private async Task OpenOrder(WorkOrder order)
    {
        if (order == null) return;
        try
        {
            StatusBanner = $"Se încarcă operațiile pentru {order.Id}...";

            var operatiiDinDb = await _maintenanceService.GetOperationsForOrderAsync(order.Id);

            order.Operations.Clear();
            foreach (var op in operatiiDinDb)
            {
                order.Operations.Add(op);
            }

            SelectedOrder = order;

            if (IsWideScreen)
            {
                var primaOperatie = order.Operations.FirstOrDefault(o => !o.IsCompleted)
                                    ?? order.Operations.FirstOrDefault();

                if (primaOperatie != null)
                {
                    await SelectAndLoadDetailsForOperationAsync(primaOperatie);
                }
                else
                {
                    SelectedOperation = null;
                    SelectedActivity = null;
                    SpareParts.Clear();
                    SupportDocuments.Clear();
                }

                CurrentScreen = "Activity";
            }
            else
            {
                CurrentScreen = "Operations";
            }

            StatusBanner = $"Online ({order.Operations.Count} operații)";
        }
        catch (Exception ex)
        {
            StatusBanner = $"Eroare: {ex.Message}";
        }
    }

    [RelayCommand]
    private void BackToOrders()
    {
        ApplyFilter();
        CurrentScreen = "Orders";
    }

    [RelayCommand]
    private async Task OpenOperation(WorkOperation operation)
    {
        if (operation == null) return;

        StatusBanner = "Se încarcă activitățile...";

        await SelectAndLoadDetailsForOperationAsync(operation);

        CurrentScreen = "Activity";
        StatusBanner = $"Online ({operation.Activities.Count} activități)";
    }

    private async Task SelectAndLoadDetailsForOperationAsync(WorkOperation operation)
    {
        var activitatiDinDb = await _maintenanceService.GetActivitiesForOperationAsync(operation.Id);

        foreach (var act in activitatiDinDb)
        {
            await LoadNotesForActivityAsync(act);
        }

        operation.Activities.Clear();
        foreach (var act in activitatiDinDb)
        {
            operation.Activities.Add(act);
        }

        SelectedOperation = operation;

        var primaSelectata = operation.Activities.FirstOrDefault(a => a.IsTimerRunning)
                             ?? operation.Activities.FirstOrDefault();

        if (primaSelectata != null)
        {
            await SelectActivity(primaSelectata);
        }
        else
        {
            SelectedActivity = null;
        }

        if (IsWideScreen)
        {
            _showAllSpareParts = false;
            OnPropertyChanged(nameof(ShowAllSpareParts));
            OnPropertyChanged(nameof(ToggleSparePartsButtonText));
            OnPropertyChanged(nameof(SparePartsTitle));

            _sparePartsSearchText = string.Empty;
            OnPropertyChanged(nameof(SparePartsSearchText));

            await Task.WhenAll(
                LoadSparePartsForOperationAsync(operation),
                LoadDocumentsForOperationAsync(operation));
        }
    }

    private async Task LoadSparePartsForOperationAsync(WorkOperation operation)
    {
        try
        {
            var items = await _maintenanceService.GetSparePartsAsync(
                operation.Id,
                SparePartsSearchText,
                ShowAllSpareParts);

            SpareParts.Clear();
            foreach (var item in items)
                SpareParts.Add(item);
        }
        catch (Exception ex)
        {
            StatusBanner = $"Eroare piese: {ex.Message}";
        }
    }

    private async Task LoadDocumentsForOperationAsync(WorkOperation operation)
    {
        try
        {
            var docs = await _maintenanceService.GetDocumentsForOrderAsync(operation.IDOptes);
            SupportDocuments.Clear();
            foreach (var d in docs)
                SupportDocuments.Add(d);
        }
        catch (Exception ex)
        {
            StatusBanner = $"Eroare documente: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task SelectActivity(WorkActivity activity)
    {
        if (activity == null || SelectedOperation == null) return;

        foreach (var item in SelectedOperation.Activities)
        {
            item.IsSelected = false;
        }

        activity.IsSelected = true;
        SelectedActivity = activity;
        await LoadNotesForActivityAsync(activity);
        ShowNotification($"Selectat: #{activity.Id}");
    }


    [RelayCommand]
    private void BackToOperations()
    {
        if (SelectedActivity != null)
            SelectedActivity.IsTimerRunning = false;
        CurrentScreen = "Operations";
    }

    [RelayCommand]
    private async Task ToggleTimer(string action)
    {
        if (SelectedOperation == null) return;

        if (CurrentOperator == null || string.IsNullOrWhiteSpace(CurrentOperator.IdAngajat))
        {
            ShowNotification("Eroare: Operator neidentificat!");
            return;
        }

        if (action == "START")
        {
            if (SelectedOperation.Activities.Any(a => a.IsTimerRunning) ||
                await _maintenanceService.IsOperatorWorkingAsync(CurrentOperator.IdAngajat))
            {
                ShowNotification("Eroare: Ai deja o activitate pornită!");
                return;
            }

            try
            {
                StatusBanner = "Se pornește activitatea...";

                int newAttId = await _maintenanceService.StartActivityInDbAsync(
                    SelectedOperation,
                    CurrentOperator.IdAngajat,
                    "L");

                if (newAttId > 0)
                {
                    if (SelectedOrder != null)
                    {
                        SelectedOrder.Priority = "IN EXECUTARE";
                        SelectedOrder.IsClosed = false;
                        SelectedOrder.HasOpenActivity = true;
                    }

                    await OpenOperation(SelectedOperation);
                    ShowNotification($"Activitate pornită (#{newAttId}). Comanda este în executare.");
                }
                else
                {
                    ShowNotification("Eroare la crearea activității în DB!");
                }
            }
            catch (Exception ex)
            {
                ShowNotification($"Eroare SQL: {ex.Message}");
            }
        }
        else if (action == "PAUSE")
        {
            if (SelectedActivity == null)
            {
                ShowNotification("Eroare: Selectează o activitate din listă!");
                return;
            }

            if (!SelectedActivity.IsTimerRunning || SelectedActivity.IsClosed)
            {
                ShowNotification("Eroare: Activitatea selectată nu este în lucru!");
                return;
            }

            try
            {
                StatusBanner = $"Se pune pe pauză #{SelectedActivity.Id}...";

                bool ok = await _maintenanceService.PauseActivityInDbAsync(
                    SelectedActivity.Id,
                    CurrentOperator.IdAngajat);

                if (ok)
                {
                    if (SelectedOrder != null)
                    {
                        SelectedOrder.HasOpenActivity = false;
                    }
                    await OpenOperation(SelectedOperation);
                    ShowNotification($"Activitatea #{SelectedActivity?.Id} a fost pusă în pauză.");
                }
                else
                {
                    ShowNotification("Eroare la punerea pe pauză în DB!");
                }
            }
            catch (Exception ex)
            {
                ShowNotification($"Eroare SQL: {ex.Message}");
            }
        }
        else if (action == "STOP")
        {
            if (!SelectedOperation.Activities.Any())
            {
                ShowNotification("Eroare: Nu există nicio activitate înregistrată pe această operație!");
                return;
            }

            ShowCloseOperationModal = true;
        }
    }

    [RelayCommand]
    private void CancelCloseOperation()
    {
        ShowCloseOperationModal = false;
    }

    [RelayCommand]
    private async Task ConfirmCloseOperation()
    {
        ShowCloseOperationModal = false;
        if (SelectedOperation == null || CurrentOperator == null) return;

        try
        {
            StatusBanner = "Se închide operația...";

            bool toateOperatiileInchise = await _maintenanceService.CloseOperationInDbAsync(
                SelectedOperation,
                CurrentOperator.IdAngajat);

            SelectedOperation.IsCompleted = true;
            foreach (var act in SelectedOperation.Activities)
            {
                act.IsTimerRunning = false;
                act.IsClosed = true;
            }

            if (toateOperatiileInchise)
            {
                ShowCloseOrderModal = true;
            }
            else
            {
                ShowNotification("Operația a fost marcată ca executată!");
                if (SelectedOrder != null)
                {
                    await OpenOrder(SelectedOrder);
                }
                else
                {
                    CurrentScreen = "Operations";
                }
            }

            if (SelectedOrder != null)
            {
                SelectedOrder.HasOpenActivity = false;
            }
        }
        catch (Exception ex)
        {
            ShowNotification($"Eroare SQL: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task ConfirmCloseOrderOnly()
    {
        ShowCloseOrderModal = false;
        ShowNotification("Operația a fost executată. Comanda a rămas deschisă.");
        if (SelectedOrder != null)
        {
            await OpenOrder(SelectedOrder);
        }
        else
        {
            CurrentScreen = "Operations";
        }
    }

    [RelayCommand]
    private async Task ConfirmCloseOrderToo()
    {
        ShowCloseOrderModal = false;

        if (SelectedOperation != null)
        {
            await _maintenanceService.CloseOrderInDbAsync(SelectedOperation.IDOptes, SelectedOperation.IDCelpro);
        }

        if (SelectedOrder != null)
        {
            SelectedOrder.IsClosed = true;
            foreach (var op in SelectedOrder.Operations)
                op.IsCompleted = true;
        }

        ShowNotification($"Comanda {SelectedOrder?.Id} a fost închisă complet!");
        await LoadDataAsync();
        CurrentScreen = "Orders";
    }

    [RelayCommand]
    private async Task AddNote()
    {
        if (SelectedActivity == null || string.IsNullOrWhiteSpace(NewNoteText)) return;

        if (!int.TryParse(SelectedActivity.Id, out int idAttivita) || idAttivita <= 0)
        {
            ShowNotification("Activitatea nu are un ID valid în DB.");
            return;
        }

        string timestamp = DateTime.Now.ToString("HH:mm");
        string linieNota = $"[{timestamp}] {NewNoteText.Trim()}";

        await _maintenanceService.AddNotaInDbAsync(idAttivita, linieNota);
        NewNoteText = string.Empty;

        await LoadNotesForActivityAsync(SelectedActivity);
        ShowNotification("Notă salvată.");
    }


    [RelayCommand]
    private void IncrementPart(SparePart part)
    {
        if (part.UsedQuantity < part.StockAvailable)
            part.UsedQuantity++;
    }

    [RelayCommand]
    private void DecrementPart(SparePart part)
    {
        if (part.UsedQuantity > 0)
            part.UsedQuantity--;
    }

    [RelayCommand]
    private async Task OpenDocuments()
    {
        if (SelectedOperation == null)
        {
            ShowNotification("Selectează o operație!");
            return;
        }

        CurrentScreen = "Documents";
        IsBusy = true;
        StatusBanner = "Se încarcă documentele...";

        try
        {
            await LoadDocumentsForOperationAsync(SelectedOperation);
            StatusBanner = $"Online ({SupportDocuments.Count} documente)";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public Func<string, Task>? DeschideFisierLocalAsync { get; set; }
    public static Func<string, Task>? DeschidePdfPlatformaAsync { get; set; }

    [ObservableProperty]
    private bool _isDownloadingPdf;

    [RelayCommand]
    private async Task OpenPdfDocument(SupportDocument doc)
    {
        if (IsDownloadingPdf || doc == null) return;

        IsBusy = true;
        StatusBanner = $"Se descarcă {doc.FileName}...";

        try
        {
            IsDownloadingPdf = true;
            string? localPath = await _maintenanceService.DownloadPdfViaHttpsAsync(doc);
            if (string.IsNullOrEmpty(localPath) || !File.Exists(localPath))
            {
                ShowNotification("Eroare: PDF-ul nu a fost găsit pe server!");
                return;
            }

            if (DeschidePdfPlatformaAsync != null)
            {
                await DeschidePdfPlatformaAsync(localPath);
            }
            else if (DeschideFisierLocalAsync != null)
            {
                await DeschideFisierLocalAsync(localPath);
            }
            StatusBanner = "Online";
        }
        catch (Exception ex)
        {
            ShowNotification($"Eroare PDF: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
            IsDownloadingPdf = false;
            StatusBanner = "Online";
        }
    }

    [RelayCommand]
    private void BackToDocuments() => CurrentScreen = "Documents";

    [RelayCommand]
    private void BackToActivity() => CurrentScreen = "Activity";

    [RelayCommand]
    private void RequestCloseActivity()
    {
        if (SelectedActivity == null) return;
        SelectedActivity.IsTimerRunning = false;
        SelectedActivity.IsClosed = true;

        if (SelectedOperation != null && SelectedOperation.Activities.All(a => a.IsClosed))
        {
            SelectedOperation.IsCompleted = true;
        }

        ShowCloseOrderModal = true;
    }

    [RelayCommand]
    private void ConfirmCloseActivityOnly()
    {
        ShowCloseOrderModal = false;
        ShowNotification("Activitate închisă. Comanda rămâne deschisă.");
        CurrentScreen = "Operations";
    }

    [ObservableProperty]
    private string _connectionDotColor = "#EF4444";

    [RelayCommand]
    private async Task SendMessage()
    {
        if (string.IsNullOrWhiteSpace(NewMessageText)) return;
        string textDeTrimis = NewMessageText.Trim();
        NewMessageText = string.Empty;

        Messages.Add(new ChatMessage
        {
            Sender = "Eu (Operator)",
            Timestamp = DateTime.Now.ToString("HH:mm"),
            Text = textDeTrimis,
            RelatedOrderId = SelectedOrder?.Id ?? "#1042",
            IsMine = true
        });

        await _signalRService.TrimiteChatAsync("Operator Calypso", textDeTrimis);
    }

    private void ShowNotification(string msg)
    {
        StatusBanner = msg;
    }

    [RelayCommand]
    private async Task LoadDataAsync()
    {
        StatusBanner = "Se încarcă comenzile din DB...";

        string idDip = CurrentOperator?.IdAngajat ?? string.Empty;
        var comenziDinDb = await _maintenanceService.GetOrdersFromDbAsync(idDip);

        AllOrders.Clear();
        foreach (var cmd in comenziDinDb)
        {
            AllOrders.Add(cmd);
        }

        ApplyFilter();

        if (IsWideScreen && FilteredOrders.Count > 0)
        {
            var comandaDeSelectat = FilteredOrders.FirstOrDefault(o => o.Id == SelectedOrder?.Id)
                                    ?? FilteredOrders.First();
            await OpenOrder(comandaDeSelectat);
        }

        StatusBanner = $"Online ({AllOrders.Count} comenzi)";
    }

    [RelayCommand]
    private async Task Reconnect()
    {
        StatusBanner = "Se reconectează...";
        await _signalRService.ForteazaReconectareAsync();
    }

    [ObservableProperty]
    private string _matricolaInput = string.Empty;

    [ObservableProperty]
    private string _loginErrorMessage = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowBottomNavBar))]
    private OperatorInfo? _currentOperator;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowBottomNavBar))]
    private bool _isKeyboardOpen;

    public bool ShowBottomNavBar => CurrentOperator != null && !IsKeyboardOpen && !IsWideScreen;

    private readonly string _savedMatricolaPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "calypso_matricola.txt");

    [RelayCommand]
    private async Task Login()
    {
        StatusBanner = "Am apăsat Login...";
        LoginErrorMessage = string.Empty;

        if (string.IsNullOrWhiteSpace(MatricolaInput))
        {
            LoginErrorMessage = "Introduceți numărul de matricolă!";
            return;
        }

        if (!_signalRService.EsteConectat)
        {
            LoginErrorMessage = "Aplicația nu este conectată la server!";
            return;
        }

        StatusBanner = "Se verifică matricula...";
        var operatorGasit = await _maintenanceService.LoginByMatricolaAsync(MatricolaInput);

        if (operatorGasit == null)
        {
            LoginErrorMessage = "Matricula nu s-a găsit!";
            StatusBanner = "Online";
            return;
        }

        CurrentOperator = operatorGasit;

        try { File.WriteAllText(_savedMatricolaPath, operatorGasit.Matricola); } catch { }

        CurrentScreen = "Orders";
        await LoadDataAsync();
    }

    [RelayCommand]
    private void Logout()
    {
        CurrentOperator = null;
        SelectedOrder = null;
        SelectedOperation = null;
        SelectedActivity = null;
        AllOrders.Clear();
        FilteredOrders.Clear();
        SpareParts.Clear();
        SupportDocuments.Clear();
        CurrentScreen = "Login";
    }

    partial void OnCurrentScreenChanged(string value)
    {
        OnPropertyChanged(nameof(IsLoginVisible));
        OnPropertyChanged(nameof(ShowMobileLayout));
        OnPropertyChanged(nameof(ShowDesktopLayout));
    }

    partial void OnIsWideScreenChanged(bool value)
    {
        if (value && CurrentOperator != null)
        {
            if (SelectedOrder == null && FilteredOrders.Count > 0)
            {
                _ = OpenOrder(FilteredOrders.First());
            }
            else if (SelectedOrder != null && SelectedOperation == null && SelectedOrder.Operations.Count > 0)
            {
                _ = SelectAndLoadDetailsForOperationAsync(SelectedOrder.Operations.First());
            }
            else if (SelectedOperation != null)
            {
                _ = LoadSparePartsForOperationAsync(SelectedOperation);
                _ = LoadDocumentsForOperationAsync(SelectedOperation);
            }
        }
    }

    [RelayCommand]
    private async Task RequestDirectCloseOrder(WorkOrder order)
    {
        if (order == null) return;

        if (order.IsClosed)
        {
            ShowNotification($"Comanda {order.Id} este deja executată!");
            return;
        }

        _orderToCloseDirectly = order;
        StatusBanner = $"Se verifică operațiile pentru {order.Id}...";

        var operatii = await _maintenanceService.GetOperationsForOrderAsync(order.Id);
        int nefinalizate = operatii.Count(o => !o.IsCompleted);

        if (nefinalizate > 0)
        {
            DirectCloseOrderWarningMessage =
                $"Atenție! Comanda {order.Id} mai are {nefinalizate} operații nefinalizate.\n\n" +
                "Dacă continui, comanda va fi trecută în status EXECUTATĂ. Ești sigur că vrei să o închizi?";
        }
        else
        {
            DirectCloseOrderWarningMessage =
                $"Comanda {order.Id} va fi trecută în status EXECUTATĂ.\n\n" +
                "Confirmi închiderea acestei comenzi?";
        }

        StatusBanner = "Online";
        ShowDirectCloseOrderModal = true;
    }

    [RelayCommand]
    private void CancelDirectCloseOrder()
    {
        ShowDirectCloseOrderModal = false;
        _orderToCloseDirectly = null;
    }

    [RelayCommand]
    private async Task ConfirmDirectCloseOrder()
    {
        ShowDirectCloseOrderModal = false;
        if (_orderToCloseDirectly == null) return;

        var comandaDeInchis = _orderToCloseDirectly;
        _orderToCloseDirectly = null;

        try
        {
            StatusBanner = $"Se închide comanda {comandaDeInchis.Id}...";

            string idDip = CurrentOperator?.IdAngajat ?? string.Empty;
            bool ok = await _maintenanceService.CloseOrderByOrderIdAsync(comandaDeInchis.Id, idDip);

            if (ok)
            {
                await LoadDataAsync();
                ShowNotification($"Comanda {comandaDeInchis.Id} a fost trecută în EXECUTATĂ!");
            }
            else
            {
                ShowNotification("Eroare la închiderea comenzii în DB!");
            }
        }
        catch (Exception ex)
        {
            ShowNotification($"Eroare SQL: {ex.Message}");
        }
    }

    [ObservableProperty]
    private string _sparePartsSearchText = string.Empty;

    [ObservableProperty]
    private bool _showAllSpareParts = false;

    public string ToggleSparePartsButtonText => ShowAllSpareParts ? "Piese folosite" : "Toate piesele";
    public string SparePartsTitle => ShowAllSpareParts ? "Catalog pieselor" : "Piese folosite";

    partial void OnShowAllSparePartsChanged(bool value)
    {
        OnPropertyChanged(nameof(ToggleSparePartsButtonText));
        OnPropertyChanged(nameof(SparePartsTitle));
        _ = LoadSparePartsAsync();
    }

    [RelayCommand]
    private async Task OpenSparePartsAsync()
    {
        if (SelectedOperation == null)
        {
            StatusBanner = "Selectează mai întâi o operație!";
            return;
        }

        CurrentScreen = "SpareParts";
        ShowAllSpareParts = false;
        SparePartsSearchText = string.Empty;
        await LoadSparePartsAsync();
    }

    [RelayCommand]
    private async Task LoadSparePartsAsync()
    {
        if (SelectedOperation == null) return;

        IsBusy = true;
        try
        {
            var items = await _maintenanceService.GetSparePartsAsync(
                SelectedOperation.Id,
                SparePartsSearchText,
                ShowAllSpareParts);

            SpareParts.Clear();
            foreach (var item in items)
                SpareParts.Add(item);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void IncrementSparePart(SparePart? item)
    {
        if (item == null) return;

        if (item.DisplayStock <= 0)
        {
            OutOfStockWarningMessage = $"Piesa {item.Code} ({item.Name}) are stocul epuizat în depozit (Stoc: 0)!";
            ShowOutOfStockModal = true;
            return;
        }

        item.Quantity++;
        item.QuantityDiff++;
    }

    [RelayCommand]
    private void DecrementSparePart(SparePart? item)
    {
        if (item != null && item.Quantity > 0)
        {
            item.Quantity--;
            item.QuantityDiff--;
        }

    }

    [RelayCommand]
    private async Task SaveSparePartsAsync()
    {
        if (SelectedOperation == null) return;

        IsBusy = true;
        await Task.Yield();
        _showAllSpareParts = false;
        OnPropertyChanged(nameof(ShowAllSpareParts));
        OnPropertyChanged(nameof(ToggleSparePartsButtonText));
        OnPropertyChanged(nameof(SparePartsTitle));
        try
        {
            foreach (var part in SpareParts.Where(p => p.HasChanges))
            {
                await _maintenanceService.SaveSparePartUsageAsync(
                    SelectedOperation.IDOptes.ToString(),
                    SelectedOperation.Id,
                    SelectedOperation.IDAttivita.ToString(),
                    part);
            }

            _searchCts?.Cancel();

            _showAllSpareParts = false;
            OnPropertyChanged(nameof(ShowAllSpareParts));

            _sparePartsSearchText = string.Empty;
            OnPropertyChanged(nameof(SparePartsSearchText));

            StatusBanner = "Consumul de piese a fost salvat!";
            await LoadSparePartsAsync();
        }
        catch (Exception ex)
        {
            StatusBanner = $"Eroare salvare piese: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private CancellationTokenSource? _searchCts;

    partial void OnSparePartsSearchTextChanged(string value)
    {
        _searchCts?.Cancel();
        _searchCts = new CancellationTokenSource();
        var token = _searchCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(350, token);
                await Dispatcher.UIThread.InvokeAsync(LoadSparePartsAsync);
            }
            catch (TaskCanceledException) { }
        }, token);
    }

    [ObservableProperty]
    private bool _showUnsavedSparePartsModal;

    [RelayCommand]
    private void GoBackFromSpareParts()
    {
        if (SpareParts.Any(p => p.HasChanges))
        {
            ShowUnsavedSparePartsModal = true;
            return;
        }

        CurrentScreen = "Activity";
    }

    [RelayCommand]
    private void CancelLeaveSpareParts()
    {
        ShowUnsavedSparePartsModal = false;
    }

    [RelayCommand]
    private void DiscardSparePartsAndLeave()
    {
        ShowUnsavedSparePartsModal = false;
        CurrentScreen = "Activity";
    }

    [RelayCommand]
    private async Task SaveSparePartsAndLeaveAsync()
    {
        ShowUnsavedSparePartsModal = false;
        await SaveSparePartsAsync();
        CurrentScreen = "Activity";
    }

    [ObservableProperty]
    private bool _showOutOfStockModal;

    [ObservableProperty]
    private string _outOfStockWarningMessage = string.Empty;

    [RelayCommand]
    private void CloseOutOfStockModal()
    {
        ShowOutOfStockModal = false;
    }

    public bool CanOpenPdf => !IsDownloadingPdf;

    private async Task LoadNotesForActivityAsync(WorkActivity? activity)
    {
        if (activity == null) return;
        if (!int.TryParse(activity.Id, out int idAttivita) || idAttivita <= 0) return;

        activity.Notes = await _maintenanceService.GetNoteTextByAttivitaAsync(idAttivita);
    }
}
