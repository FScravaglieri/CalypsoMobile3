using System;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CalypsoMobile.Models;

public partial class WorkOrder : ObservableObject
{
    public string Id { get; set; } = string.Empty;
    public string MachineName { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public string Priority { get; set; } = "NORMAL"; // URGENT / NORMAL
    public string PriorityColor => Priority == "URGENT" ? "#EF4444" : "#F59E0B";

    [ObservableProperty]
    private bool _isClosed;

    // Această proprietate controlează iconița "Work in Progress"
    [ObservableProperty]
    private bool _hasOpenActivity;
    public ObservableCollection<WorkOperation> Operations { get; set; } = new();

    public string ProgressText
    {
        get
        {
            int done = 0;
            foreach (var op in Operations)
                if (op.IsCompleted) done++;
            return $"{done}/{Operations.Count} Operații finalizate";
        }
    }
}

public partial class WorkOperation : ObservableObject
{
    public string Id { get; set; } = string.Empty;
    public int Sequence { get; set; }
    public string Title { get; set; } = string.Empty;

    public int IDOptes { get; set; }
    public int IDAnaLav { get; set; }
    public int IDAttivita { get; set; }
    public int IDCelpro { get; set; }
    public int IDSchedDip { get; set; }

    [ObservableProperty]
    private bool _isCompleted;

    public string StatusLabel => IsCompleted ? "✅ FINALIZATĂ" : "⏳ ÎN LUCRU";
    public ObservableCollection<WorkActivity> Activities { get; set; } = new();
}

public partial class WorkActivity : ObservableObject
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string StatusText => IsClosed ? "OPRITĂ" : "ÎN LUCRU";
    public string StatusColor => IsClosed ? "#6B7280" : "#10B981"; // Gri pentru închisă, Verde pentru în lucru
    [ObservableProperty]
    private bool _isClosed;

    [ObservableProperty]
    private string _notes = string.Empty;

    [ObservableProperty]
    private TimeSpan _elapsedTime = TimeSpan.Zero;

    [ObservableProperty]
    private bool _isTimerRunning;
    
    [ObservableProperty]
    private bool _isSelected;

    public ObservableCollection<SparePart> SpareParts { get; set; } = new();
    public ObservableCollection<SupportDocument> Documents { get; set; } = new();
}

public partial class SparePart : ObservableObject
{
    public int IdArtico { get; set; }
    public int IdOpsdlfasMat { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Unit { get; set; } = "BUC";
    public int StockAvailable { get; set; }
    public int QuantityDiff { get; set; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Quantity))]
    [NotifyPropertyChangedFor(nameof(HasChanges))]
    [NotifyPropertyChangedFor(nameof(DisplayStock))]
    private int _usedQuantity;

    public int Quantity
    {
        get => UsedQuantity;
        set => UsedQuantity = value;
    }

    public int OriginalQuantity { get; set; }
    public bool HasChanges => UsedQuantity != OriginalQuantity;

    // Calculează dinamic stocul afișat în interfață în funcție de diferența față de cantitatea inițială
    public int DisplayStock => StockAvailable - (UsedQuantity - OriginalQuantity);
}


public class SupportDocument
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string ServerPath { get; set; } = string.Empty; // Coloana NOMDIS din DISEGNI
    public string FileSize { get; set; } = string.Empty;
    public string MockPdfContent { get; set; } = string.Empty;
}

public class ChatMessage
{
    public string Sender { get; set; } = string.Empty;
    public string Timestamp { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public string RelatedOrderId { get; set; } = string.Empty;
    public bool IsMine { get; set; }
}
public class CerereComanda
{
    public string Expeditor { get; set; } = string.Empty;
    public string TipComanda { get; set; } = string.Empty; // "CHAT" sau "EXECUTASQL"
    public string TextComanda { get; set; } = string.Empty;
    public DateTime DataOraProgramata { get; set; }
}

public class OperatorInfo
{
    public string Matricola { get; set; } = string.Empty;
    public string Nume { get; set; } = string.Empty;          // descr1
    public string IdAngajat { get; set; } = string.Empty;     // dipendenti.ID
    public string Sectie { get; set; } = string.Empty;        // REPCDC.DESCR
    public string GrupId { get; set; } = string.Empty;        // GRUPPOTES.ID
    public string GrupNume { get; set; } = string.Empty;      // GRUPPOTES.NOME
    public bool IsChef { get; set; }                          // Șef de zonă / Calitate
}

