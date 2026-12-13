using CalypsoMobile.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using static System.Net.WebRequestMethods;
using static System.Runtime.InteropServices.JavaScript.JSType;
namespace CalypsoMobile.Services;

public class MaintenanceService
{
    private readonly SignalRService _signalRService;
    // 1. Primește conexiunea SignalR existentă
    public MaintenanceService(SignalRService signalRService)
    {
        _signalRService = signalRService;
    }
    public async Task<List<WorkOrder>> GetOrdersAsync()
    {
        List<WorkOrder> listaComenzi = new List<WorkOrder>();
        // Aici poți înlocui ulterior cu un apel HTTP (API) sau interogare SQLite
        await Task.Delay(50);

        var doc1 = new SupportDocument
        {
            Title = "Manual Presă Hidraulică P-04 (Cap. 3)",
            FileName = "Manual_Presa_P04_Cap3.pdf",
            FileSize = "2.4 MB",
            MockPdfContent = "PROCEDURĂ STANDARD MENTENANȚĂ - PRESĂ P-04\n\n1. Opriți alimentarea electrică..."
        };

        var act1 = new WorkActivity
        {
            Id = "ACT-201",
            Title = "Demontare cilindru principal și înlocuire garnitură",
            Notes = "• [09:45] Verificat presiune reziduală = 0 bar.",
            ElapsedTime = TimeSpan.FromMinutes(18)
        };
        act1.SpareParts.Add(new SparePart { Code = "GRN-502", Name = "Garnitură etanșare 50mm", Unit = "buc", StockAvailable = 12, UsedQuantity = 2 });
        act1.Documents.Add(doc1);

        var order1 = new WorkOrder
        {
            Id = "#1042",
            MachineName = "Presă Hidraulică P-04",
            Location = "Hala B, Linia 2",
            Priority = "URGENT"
        };
        var op2 = new WorkOperation { Id = "OP-2", Sequence = 2, Title = "Înlocuire garnitură cilindru", IsCompleted = false };
        op2.Activities.Add(act1);
        order1.Operations.Add(op2);

        var order2 = new WorkOrder
        {
            Id = "#1043",
            MachineName = "Presă Hidraulică P-05",
            Location = "Hala B, Linia 2",
            Priority = "URGENT"
        };
        var order3 = new WorkOrder
        {
            Id = "#1043",
            MachineName = "Presă Hidraulică P-06",
            Location = "Hala B, Linia 2",
            Priority = "NORMAL"
        };
        
        listaComenzi.Add(order1);
        listaComenzi.Add(order2);
        listaComenzi.Add(order3);

        return listaComenzi;
    }
    // 2. Metodă curată care interoghează DB-ul și returnează direct lista de WorkOrder
    public async Task<List<WorkOrder>> GetOrdersFromDbAsync(string idDipend = "")
    {
        string conditieOperator = string.IsNullOrWhiteSpace(idDipend)
        ? "0"
        : $"CASE WHEN EXISTS (SELECT 1 FROM [dbo].[ATTIVITA] a WHERE a.IDOPTES = OPTES.ID AND a.IDDIPEND = {idDipend} AND a.APERTO = -1) THEN 1 ELSE 0 END";
        //string sql = "SELECT * FROM [PWCALYPSO].[dbo].[COMENZI]";
        string sql = $@"SELECT 
               OPTES.ID
                ,RIFERI1 as CS
               ,ANNOP as 'An'
                , TRIM(ARTICO.CODICE) as Produs
                , TRIM(ARTICO.DESCR) as 'Descriptie produsului'
				, CELPRO.CODICE as Masina
                ,({conditieOperator}) AS HasOpenActivity
				, TRIM(CELPRO.DESCR) as 'Descriptie masinii'
               , CASE OPTES.stato
                   WHEN 'P' THEN 'Propusa'
                   WHEN 'C' THEN 'Confirmata'
                   WHEN 'M' THEN 'Gata pentru executare'
                   WHEN 'L' THEN 'In executare'
                   WHEN 'A' THEN 'Anulata'
                   WHEN 'E' THEN 'Executata'
                   WHEN 'R' THEN 'Intartiata'
                   WHEN 'S' THEN 'Suspendata'
                   ELSE 'Unknown' 
                   END AS 'Statu' 
               , CAST(DATEADD(day, DATEMI-2, '1900-01-01') AS DATE) as 'Emitere'
               , CAST(DATEADD(day, DATRIC-2, '1900-01-01') AS DATE) as 'Livrare solicitata'
               , (CASE WHEN DATFLA > 0 THEN FORMAT(CAST(DATEADD(day, DATFLA-2, '1900-01-01') AS DATE), 'dd/MM/yy')      
                    ELSE ''
                    END) AS 'Incepere executare'
               , (CASE WHEN DATEVA > 0 THEN FORMAT(CAST(DATEADD(day, DATEVA-2, '1900-01-01') AS DATE), 'dd/MM/yy')      
                    ELSE ''
                    END) AS Livare

             FROM OPTES
             INNER JOIN ARTICO ON ARTICO.ID = OPTES.IDARTICO
             LEFT JOIN PWCALYPSO.dbo.PWRECURRING ON PWCALYPSO.dbo.PWRECURRING.IDOPTES = OPTES.ID
			 LEFT JOIN CELPRO on CELPRO.ID = OPTES.IDCELPRO
             WHERE OPTES.STATO <> 'A' and ARTICO.IDGRUPPI = 63  
             ORDER by ANNOP DESC, NUMOP DESC";

        string? raspuns = await _signalRService.ExecutaSqlCuRaspunsAsync(sql);

        if (string.IsNullOrWhiteSpace(raspuns) || raspuns.StartsWith("EROARE_SQL"))
        {
            return new List<WorkOrder>(); // Returnează listă goală dacă nu are răspuns
        }

        try
        {
            // Citim JSON-ul dinamic (exact așa cum îl trimite serverul din DataTable)
            var randuri = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(raspuns);
            var listaComenzi = new List<WorkOrder>();

            if (randuri == null) return listaComenzi;

            foreach (var r in randuri)
            {
                // Extragem valorile din coloanele tale SQL
                string idIntern = r.TryGetValue("ID", out var vId) ? vId.ToString() : "";
                int.TryParse(idIntern, out int idOptesVal);
                string cs = r.TryGetValue("CS", out var vCs) && vCs.ValueKind != JsonValueKind.Null ? vCs.ToString().Trim() : idIntern;
                string masinaCod = r.TryGetValue("Masina", out var vMas) && vMas.ValueKind != JsonValueKind.Null ? vMas.ToString().Trim() : "";
                string masinaDesc = r.TryGetValue("Descriptie masinii", out var vDescM) && vDescM.ValueKind != JsonValueKind.Null ? vDescM.ToString().Trim() : "Utilaj nespecificat";
                string produsDesc = r.TryGetValue("Descriptie produsului", out var vProd) && vProd.ValueKind != JsonValueKind.Null ? vProd.ToString().Trim() : "";
                string status = r.TryGetValue("Statu", out var vStat) && vStat.ValueKind != JsonValueKind.Null ? vStat.ToString() : "Unknown";
                string livrareBruta = r.TryGetValue("Livrare solicitata", out var vLiv) && vLiv.ValueKind != JsonValueKind.Null
                    ? vLiv.ToString()
                    : "";
                bool areActivitateDeschisa = r.TryGetValue("HasOpenActivity", out var vOpen) && vOpen.ToString() == "1";

                // Eliminăm timpul (T00:00:00) și păstrăm doar ziua în formatul dd.MM.yyyy
                string livrare = DateTime.TryParse(livrareBruta, out var dtLivrare)
                    ? dtLivrare.ToString("dd.MM.yyyy")
                    : livrareBruta.Split('T')[0];
                // Stabilim prioritatea pentru filtrul din aplicație ("URGENT" vs "NORMAL")
                // De exemplu, dacă este "Intarziata" o marcăm ca URGENT
                bool esteUrgenta = status.Equals("Intarziata", StringComparison.OrdinalIgnoreCase);

                var comanda = new WorkOrder
                {
                    Id = string.IsNullOrWhiteSpace(cs) ? $"#{idIntern}" : $"#{cs}",
                    MachineName = string.IsNullOrWhiteSpace(masinaCod) ? masinaDesc : $"{masinaCod} - {masinaDesc}",
                    Location = $"{produsDesc}\nTermen: {livrare}",
                    Priority = esteUrgenta ? "URGENT" : status.ToUpper(),
                    IsClosed = status.Equals("Executata", StringComparison.OrdinalIgnoreCase),
                    HasOpenActivity = areActivitateDeschisa

                };

                listaComenzi.Add(comanda);
            }


            return listaComenzi;
        }
        catch
        {
            // Dacă serverul trimite alt format (text simplu), îl poți parsa aici
            return new List<WorkOrder>();
        }
    }

    public async Task<OperatorInfo?> LoginByMatricolaAsync(string matricola)
    {
        if (string.IsNullOrWhiteSpace(matricola)) return null;

        // Protecție simplă împotriva apostrofului în SQL
        string matCurata = matricola.Trim().Replace("'", "''");

        string sql = $@" 
SELECT TOP 1
    persone.descr1 AS Nume,
    dipendenti.Matricola,
    dipendenti.ID AS IdAngajat,
    ISNULL(REPCDC.DESCR, '') AS Sectie,
    ISNULL(GRUPPOTES.NOME, '') AS GrupNume,
    ISNULL(CAST(GRUPPOTES.IDDIPEND AS VARCHAR(20)), '') AS GrupSefId,
    ISNULL(CAST(GRUPPOTES.ID AS VARCHAR(20)), '') AS GrupId
FROM persone
INNER JOIN dipendenti ON dipendenti.IDPERSONA = persone.id
LEFT JOIN REPCDC ON REPCDC.ID = dipendenti.IDREP
LEFT JOIN GRUPPORIG ON GRUPPORIG.IDDIPEND = dipendenti.ID
LEFT JOIN GRUPPOTES ON GRUPPOTES.ID = GRUPPORIG.IDGRUPPOTES
WHERE dipendenti.Matricola = '{matCurata}'";

        string? raspuns = await _signalRService.ExecutaSqlCuRaspunsAsync(sql);

        if (string.IsNullOrWhiteSpace(raspuns) || raspuns.StartsWith("EROARE_SQL"))
            return null;

        try
        {
            var randuri = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(raspuns);
            if (randuri == null || randuri.Count == 0) return null;

            var r = randuri[0];
            string idAngajat = r.TryGetValue("IdAngajat", out var vId) ? vId.ToString().Trim() : "";
            string grupSefId = r.TryGetValue("GrupSefId", out var vSef) ? vSef.ToString().Trim() : "";
            string grupNume = r.TryGetValue("GrupNume", out var vGrNume) ? vGrNume.ToString().Trim() : "";

            // Aceeași regulă ca în Intro.cs pentru isChef
            bool isChef = (!string.IsNullOrEmpty(idAngajat) && idAngajat == grupSefId) ||
                          grupNume.Contains("CALITATE", StringComparison.OrdinalIgnoreCase);

            return new OperatorInfo
            {
                Matricola = matCurata,
                Nume = r.TryGetValue("Nume", out var vNume) ? vNume.ToString().Trim() : "",
                IdAngajat = idAngajat,
                Sectie = r.TryGetValue("Sectie", out var vSec) ? vSec.ToString().Trim() : "",
                GrupId = r.TryGetValue("GrupId", out var vGrId) ? vGrId.ToString().Trim() : "",
                GrupNume = grupNume,
                IsChef = isChef
            };
        }
        catch
        {
            return null;
        }
    }
    public async Task<List<WorkOperation>> GetOperationsForOrderAsync(string orderId)
    {
        var listaOperatii = new List<WorkOperation>();
        if (string.IsNullOrWhiteSpace(orderId)) return listaOperatii;

        string cleanOrderId = orderId.Replace("#", "").Trim().Replace("'", "''");

        string sql = $@"SELECT  
        ISNULL(FORMAT(CONVERT(datetime, PWCALYPSO.dbo.PWSCHEDULING.DATIN - 2), 'dd/MM/yy'), '') AS DinData,
        OPSDLFAS.id AS IDFase,
        ISNULL(PWCALYPSO.dbo.PWSCHEDDIP.id, 0) AS IDAttivita,
        OPTES.ID AS IDOptes,
        ANALAV.ID AS IDAnaLav,
        ISNULL(CELPRO.ID, 0) AS IDCelpro,
        TRIM(ISNULL(CELPRO.CODICE, '')) AS Masina,
        OPTES.NUMOP AS Comanda,
        TRIM(ANALAV.DESCR) AS NumeOperatie,
        OPTES.QTAOP AS CantitateComandata,
        ISNULL((SELECT SUM(qtap) FROM attivita WHERE attivita.IDOPSDLFAS = OPSDLFAS.ID), 0) AS CantitateProdusa,
        ISNULL((SELECT SUM(qtas) FROM attivita WHERE attivita.IDOPSDLFAS = OPSDLFAS.ID), 0) AS Deseuri,
        OPSDLFAS.SEQUEN,
        CASE 
            WHEN ISNULL(PWCALYPSO.dbo.PWSCHEDDIP.status, 0) = 1 
              OR EXISTS (SELECT 1 FROM attivita WHERE attivita.IDOPSDLFAS = OPSDLFAS.ID AND attivita.FINEFASE = -1)
            THEN 1 
            ELSE 0 
        END AS Status
    FROM OPSDLFAS
    INNER JOIN OPTES ON OPTES.ID = OPSDLFAS.idOPTES
    INNER JOIN ARTICO ON ARTICO.ID = OPTES.IDARTICO
    INNER JOIN lavorazioni ON LAVORAZIONI.id = OPSDLFAS.IDLAV
    INNER JOIN analav ON analav.id = lavorazioni.IDANALAV
    LEFT JOIN PWCALYPSO.dbo.PWSCHEDULING ON PWCALYPSO.dbo.PWSCHEDULING.IDOPSDLFAS = OPSDLFAS.id
    LEFT JOIN PWCALYPSO.dbo.PWSCHEDDIP ON PWCALYPSO.dbo.PWSCHEDDIP.IDSCHED = PWCALYPSO.dbo.PWSCHEDULING.ID
    LEFT JOIN CELPRO ON CELPRO.ID = ISNULL(PWCALYPSO.dbo.PWSCHEDULING.IDCELLPRO, OPTES.IDCELPRO)
    WHERE (TRIM(ISNULL(OPTES.RIFERI1, '')) = '{cleanOrderId}' 
       OR CAST(OPTES.NUMOP AS VARCHAR(30)) = '{cleanOrderId}' 
       OR CAST(OPTES.ID AS VARCHAR(20)) = '{cleanOrderId}')
    ORDER BY OPSDLFAS.SEQUEN ASC";

        string? raspuns = await _signalRService.ExecutaSqlCuRaspunsAsync(sql);

        if (string.IsNullOrWhiteSpace(raspuns) || raspuns.StartsWith("EROARE_SQL"))
            return listaOperatii;

        try
        {
            var randuri = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(raspuns);
            if (randuri == null) return listaOperatii;

            foreach (var r in randuri)
            {
                string idFase = r.TryGetValue("IDFase", out var vFase) ? vFase.ToString().Trim() : "";
                string idAttivita = r.TryGetValue("IDAttivita", out var vAct) ? vAct.ToString().Trim() : "";
                string numeOp = r.TryGetValue("NumeOperatie", out var vOp) && vOp.ValueKind != JsonValueKind.Null ? vOp.ToString().Trim() : "Operație";
                string masina = r.TryGetValue("Masina", out var vMas) && vMas.ValueKind != JsonValueKind.Null ? vMas.ToString().Trim() : "";
                string dinData = r.TryGetValue("DinData", out var vData) && vData.ValueKind != JsonValueKind.Null ? vData.ToString().Trim() : "";
                int seq = r.TryGetValue("SEQUEN", out var vSeq) && vSeq.TryGetInt32(out var sVal) ? sVal : 0;
                bool esteFinalizata = r.TryGetValue("Status", out var vStat) && vStat.ToString() == "1";

                int idOptes = r.TryGetValue("IDOptes", out var vOpt) && vOpt.TryGetInt32(out var optVal) ? optVal : 0;
                int idAnaLav = r.TryGetValue("IDAnaLav", out var vAna) && vAna.TryGetInt32(out var anaVal) ? anaVal : 0;
                int idCelpro = r.TryGetValue("IDCelpro", out var vCel) && vCel.TryGetInt32(out var celVal) ? celVal : 0;
                int.TryParse(idAttivita, out int idSchedDip);

                var operatie = new WorkOperation
                {
                    Id = idFase,
                    Sequence = seq,
                    Title = string.IsNullOrEmpty(dinData) ? numeOp : $"{numeOp} ({dinData})",
                    IsCompleted = esteFinalizata,
                    IDOptes = idOptes,
                    IDAttivita = int.Parse(idAttivita),
                    IDAnaLav = idAnaLav,
                    IDCelpro = idCelpro,
                    IDSchedDip = idSchedDip
                };

                operatie.Activities.Add(new WorkActivity
                {
                    Id = idAttivita == "0" ? idFase : idAttivita,
                    Title = string.IsNullOrEmpty(masina) ? numeOp : $"{numeOp} - Utilaj: {masina}",
                    IsClosed = esteFinalizata
                });

                listaOperatii.Add(operatie);
            }
        }
        catch
        {
            return new List<WorkOperation>();
        }

        return listaOperatii;
    }

    /// <summary>
    /// Verifică în baza de date dacă operatorul are deja o activitate pornită (APERTO = -1).
    /// </summary>
    public async Task<bool> IsOperatorWorkingAsync(string idDipend)
    {
        if (string.IsNullOrWhiteSpace(idDipend)) return false;

        string sql = $@"SELECT COUNT(1) AS ActiveCount 
                    FROM [dbo].[ATTIVITA] 
                    WHERE IDDIPEND = {idDipend} AND APERTO = -1;";

        string? raspuns = await _signalRService.ExecutaSqlCuRaspunsAsync(sql);
        if (string.IsNullOrWhiteSpace(raspuns) || raspuns.StartsWith("EROARE_SQL"))
            return false;

        try
        {
            var randuri = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(raspuns);
            if (randuri != null && randuri.Count > 0 && randuri[0].TryGetValue("ActiveCount", out var vCount))
            {
                return int.Parse(vCount.ToString()) > 0;
            }
        }
        catch { }

        return false;
    }

    /// <summary>
    /// START: Pornește activitatea (APERTO = -1) și trece comanda OPTES în status 'L' (În executare).
    /// </summary>
    public async Task<int> StartActivityInDbAsync(WorkOperation operation, string idDipend, string tipoAtt = "L")
    {
        if (operation == null || string.IsNullOrWhiteSpace(idDipend)) return 0;

        string tipoAttScurt = string.IsNullOrWhiteSpace(tipoAtt) ? "L" : tipoAtt.Trim().Substring(0, 1);

        double oaDate = DateTime.Now.ToOADate();
        int datIn = (int)oaDate;
        double oraIn = oaDate - datIn;

        string oraInStr = oraIn.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string idSchedDipSql = operation.IDSchedDip > 0 ? operation.IDSchedDip.ToString() : "0";

        string sql = $@"DECLARE @NewAttId INT = 0;

    -- 1. Inserăm activitatea cu APERTO = -1
    INSERT INTO [dbo].[ATTIVITA]
        ([IDCELPRO], [IDDIPEND], [IDANALAV], [IDOPTES], [IDOPSDLFAS], [TIPOATT], [DATIN], [ORAIN], [DATFI], [ORAFI], [FINEFASE], [APERTO], [IDSCHEDDIP])
    VALUES
        ({operation.IDCelpro}, {idDipend}, {operation.IDAnaLav}, {operation.IDOptes}, {operation.Id}, '{tipoAttScurt}', {datIn}, {oraInStr}, 0, 0, 0, -1, {idSchedDipSql});

    SET @NewAttId = CAST(SCOPE_IDENTITY() AS INT);

    IF @NewAttId > 0
    BEGIN
        -- 2. Punem comanda în executare ('L') dacă nu este deja executată/anulată
        UPDATE [dbo].[OPTES]
        SET STATO = 'L',
            DATFLA = CASE WHEN ISNULL(DATFLA, 0) = 0 THEN {datIn} ELSE DATFLA END
        WHERE ID = {operation.IDOptes} AND STATO NOT IN ('E', 'A');

        IF {operation.IDCelpro} > 0
        BEGIN
            INSERT INTO PWCALYPSO.dbo.PWSCHEDMAC (IDATT, IDCELPRO) VALUES (@NewAttId, {operation.IDCelpro});
        END

        IF {operation.IDSchedDip} > 0
        BEGIN
            UPDATE PWCALYPSO.dbo.PWSCHEDDIP SET IDACTION = CAST(@NewAttId AS VARCHAR(20)) WHERE ID = {idSchedDipSql};
        END
    END

    SELECT @NewAttId AS NewActivityId;";

        string? raspuns = await _signalRService.ExecutaSqlCuRaspunsAsync(sql);

        if (string.IsNullOrWhiteSpace(raspuns) || raspuns.StartsWith("EROARE_SQL"))
        {
            throw new Exception(raspuns ?? "Nu s-a primit răspuns de la server.");
        }

        try
        {
            var randuri = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(raspuns);
            if (randuri != null && randuri.Count > 0 && randuri[0].TryGetValue("NewActivityId", out var vNewId))
            {
                return int.Parse(vNewId.ToString());
            }
        }
        catch { }

        return 0;
    }

    /// <summary>
    /// PAUZĂ: Pune în pauză activitatea selectată (APERTO = 0, FINEFASE = 0).
    /// </summary>
    public async Task<bool> PauseActivityInDbAsync(string idAttivita, string idDipend)
    {
        if (string.IsNullOrWhiteSpace(idAttivita) || idAttivita == "0") return false;

        double oaDate = DateTime.Now.ToOADate();
        int datFi = (int)oaDate;
        double oraFi = oaDate - datFi;
        string oraFiStr = oraFi.ToString(System.Globalization.CultureInfo.InvariantCulture);

        string sql = $@"DECLARE @IdOptes INT = 0;

    SELECT @IdOptes = ISNULL(IDOPTES, 0) FROM [dbo].[ATTIVITA] WHERE ID = {idAttivita};

    UPDATE [dbo].[ATTIVITA]
    SET DatFi = {datFi},
        OraFi = {oraFiStr},
        FineFase = 0,
        Aperto = 0
    WHERE ID = {idAttivita} AND APERTO = -1;

    IF @IdOptes > 0 AND '{idDipend}' <> ''
    BEGIN
        DELETE FROM PWCALYPSO.dbo.PWDIPACCESS
        WHERE ordine = 0 AND IDDIP = {idDipend} AND IDOPTES = @IdOptes;
    END

    SELECT 1 AS Rezultat;";

        string? raspuns = await _signalRService.ExecutaSqlCuRaspunsAsync(sql);
        return !string.IsNullOrWhiteSpace(raspuns) && !raspuns.StartsWith("EROARE_SQL");
    }

    /// <summary>
    /// STOP: Închide operația curentă (ultima activitate primește FINEFASE = -1 și APERTO = 0).
    /// Returnează true dacă TOATE operațiile din comandă sunt acum închise.
    /// </summary>
    public async Task<bool> CloseOperationInDbAsync(WorkOperation operation, string idDipend)
    {
        if (operation == null) return false;

        double oaDate = DateTime.Now.ToOADate();
        int datFi = (int)oaDate;
        double oraFi = oaDate - datFi;
        string oraFiStr = oraFi.ToString(System.Globalization.CultureInfo.InvariantCulture);

        string sql = $@"
    -- 1. Închidem orice pontaj deschis de pe această operație
    UPDATE [dbo].[ATTIVITA]
    SET DatFi = {datFi},
        OraFi = {oraFiStr},
        Aperto = 0
    WHERE APERTO = -1 AND IDOPSDLFAS = {operation.Id};

    -- 2. Marcăm ultima activitate a operației cu FINEFASE = -1 și APERTO = 0 (operație executată)
    UPDATE [dbo].[ATTIVITA]
    SET FINEFASE = -1,
        APERTO = 0,
        DatFi = CASE WHEN ISNULL(DatFi, 0) = 0 THEN {datFi} ELSE DatFi END,
        OraFi = CASE WHEN ISNULL(OraFi, 0) = 0 THEN {oraFiStr} ELSE OraFi END
    WHERE ID = (
        SELECT TOP 1 ID 
        FROM [dbo].[ATTIVITA] 
        WHERE IDOPSDLFAS = {operation.Id} 
        ORDER BY ID DESC
    );

    -- 3. Marcăm planificarea din PWSCHEDDIP ca executată (Status = 1)
    IF {operation.IDSchedDip} > 0
    BEGIN
        UPDATE PWCALYPSO.dbo.PWSCHEDDIP
        SET Status = 1
        WHERE ID = {operation.IDSchedDip};
    END

    -- 4. Curățăm accesul temporar din PWDIPACCESS
    IF '{idDipend}' <> ''
    BEGIN
        DELETE FROM PWCALYPSO.dbo.PWDIPACCESS
        WHERE ordine = 0 AND IDDIP = {idDipend} AND IDOPTES = {operation.IDOptes};
    END

    -- 5. Verificăm câte operații neexecutate (fără FINEFASE = -1) mai are comanda
    SELECT COUNT(1) AS OpenOpsCount
    FROM OPSDLFAS
    WHERE idOPTES = {operation.IDOptes}
      AND ISNULL((SELECT SUM(finefase) FROM attivita WHERE attivita.IDOPSDLFAS = OPSDLFAS.ID), 0) <> -1;";

        string? raspuns = await _signalRService.ExecutaSqlCuRaspunsAsync(sql);
        if (string.IsNullOrWhiteSpace(raspuns) || raspuns.StartsWith("EROARE_SQL"))
            throw new Exception(raspuns ?? "Eroare SQL la închiderea operației.");

        try
        {
            var randuri = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(raspuns);
            if (randuri != null && randuri.Count > 0 && randuri[0].TryGetValue("OpenOpsCount", out var vCount))
            {
                return int.Parse(vCount.ToString()) == 0;
            }
        }
        catch { }

        return false;
    }

    /// <summary>
    /// Închide definitiv o comandă din lista de comenzi (trece OPTES.STATO în 'E' - Executată).
    /// </summary>
    public async Task<bool> CloseOrderByOrderIdAsync(string orderId, string idDipend)
    {
        if (string.IsNullOrWhiteSpace(orderId)) return false;

        string cleanOrderId = orderId.Replace("#", "").Trim().Replace("'", "''");

        double oaDate = DateTime.Now.ToOADate();
        int datFi = (int)oaDate;
        double oraFi = oaDate - datFi;
        string oraFiStr = oraFi.ToString(System.Globalization.CultureInfo.InvariantCulture);

        string sql = $@"
    DECLARE @IdOptes INT = 0;
    DECLARE @IdCelpro INT = 0;

    SELECT TOP 1 @IdOptes = ID, @IdCelpro = ISNULL(IDCELPRO, 0)
    FROM [dbo].[OPTES]
    WHERE TRIM(ISNULL(RIFERI1, '')) = '{cleanOrderId}'
       OR CAST(NUMOP AS VARCHAR(30)) = '{cleanOrderId}'
       OR CAST(ID AS VARCHAR(20)) = '{cleanOrderId}';

    IF @IdOptes > 0
    BEGIN
        -- 1. Închidem orice pontaj rămas deschis pe această comandă
        UPDATE [dbo].[ATTIVITA]
        SET DatFi = {datFi},
            OraFi = {oraFiStr},
            FineFase = -1,
            Aperto = 0
        WHERE APERTO = -1 AND IDOPTES = @IdOptes;

        -- 2. Închidem alarmele deschise pentru utilajul comenzii
        IF @IdCelpro > 0
        BEGIN
            UPDATE [dbo].[ALLARMI]
            SET APERTO = 0,
                DATFI = {datFi},
                ORAFI = {oraFiStr}
            WHERE IDCELPRO = @IdCelpro AND APERTO = -1;
        END

        -- 3. Curățăm accesul temporar din PWDIPACCESS
        IF '{idDipend}' <> ''
        BEGIN
            DELETE FROM PWCALYPSO.dbo.PWDIPACCESS
            WHERE ordine = 0 AND IDDIP = {idDipend} AND IDOPTES = @IdOptes;
        END

        -- 4. Punem comanda în status Executată ('E')
        UPDATE [dbo].[OPTES]
        SET STATO = 'E',
            DATEVA = {datFi}
        WHERE ID = @IdOptes;
    END

    SELECT 1 AS Rezultat;";

        string? raspuns = await _signalRService.ExecutaSqlCuRaspunsAsync(sql);
        return !string.IsNullOrWhiteSpace(raspuns) && !raspuns.StartsWith("EROARE_SQL");
    }

    public async Task<List<WorkActivity>> GetActivitiesForOperationAsync(string idOpsdlFas)
    {
        var listaActivitati = new List<WorkActivity>();
        if (string.IsNullOrWhiteSpace(idOpsdlFas)) return listaActivitati;

        string sql = $@"SELECT 
        ATTIVITA.ID,
        ISNULL(PERSONE.DESCR1, 'Operator') AS OperatorNume,
        FORMAT(CONVERT(datetime, ATTIVITA.DATIN - 2), 'dd/MM/yy') AS DataInceput,
        FORMAT(DATEADD(second, ROUND(ATTIVITA.ORAIN * 86400, 0), 0), 'HH:mm') AS OraInceput,
        CASE WHEN ATTIVITA.DATFI > 0 
             THEN FORMAT(DATEADD(second, ROUND(ATTIVITA.ORAFI * 86400, 0), 0), 'HH:mm') 
             ELSE '' END AS OraSfarsit,
        ATTIVITA.APERTO,
        ATTIVITA.FINEFASE,
        ISNULL(CAST(ATTIVITA.NOTE AS VARCHAR(MAX)), '') AS Note
    FROM [dbo].[ATTIVITA]
    LEFT JOIN DIPENDENTI ON DIPENDENTI.ID = ATTIVITA.IDDIPEND
    LEFT JOIN PERSONE ON PERSONE.ID = DIPENDENTI.IDPERSONA
    WHERE ATTIVITA.IDOPSDLFAS = {idOpsdlFas}
    ORDER BY ATTIVITA.ID DESC";

        string? raspuns = await _signalRService.ExecutaSqlCuRaspunsAsync(sql);

        if (string.IsNullOrWhiteSpace(raspuns) || raspuns.StartsWith("EROARE_SQL"))
            return listaActivitati;

        try
        {
            var randuri = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(raspuns);
            if (randuri == null) return listaActivitati;

            foreach (var r in randuri)
            {
                string id = r.TryGetValue("ID", out var vId) ? vId.ToString().Trim() : "";
                string opNume = r.TryGetValue("OperatorNume", out var vOp) && vOp.ValueKind != JsonValueKind.Null ? vOp.ToString().Trim() : "Operator";
                string dataIn = r.TryGetValue("DataInceput", out var vData) && vData.ValueKind != JsonValueKind.Null ? vData.ToString().Trim() : "";
                string oraIn = r.TryGetValue("OraInceput", out var vOraI) && vOraI.ValueKind != JsonValueKind.Null ? vOraI.ToString().Trim() : "";
                string oraFi = r.TryGetValue("OraSfarsit", out var vOraF) && vOraF.ValueKind != JsonValueKind.Null ? vOraF.ToString().Trim() : "";
                string note = r.TryGetValue("Note", out var vNote) && vNote.ValueKind != JsonValueKind.Null ? vNote.ToString().Trim() : "";
                bool esteDeschisa = r.TryGetValue("APERTO", out var vAp) && vAp.ToString() == "-1";

                listaActivitati.Add(new WorkActivity
                {
                    Id = id,
                    Title = $"{opNume} | {dataIn} {oraIn} {oraFi}",
                    Notes = note,
                    IsClosed = !esteDeschisa,
                    IsTimerRunning = esteDeschisa
                });
            }
        }
        catch { }

        return listaActivitati;
    }

    /// <summary>
    /// Închide comanda din DB folosind IDOptes și IDCelpro (apelată la finalizarea tuturor operațiilor).
    /// </summary>
    public async Task<bool> CloseOrderInDbAsync(int idOptes, int idCelpro)
    {
        if (idOptes <= 0) return false;

        double oaDate = DateTime.Now.ToOADate();
        int datFi = (int)oaDate;
        double oraFi = oaDate - datFi;
        string oraFiStr = oraFi.ToString(System.Globalization.CultureInfo.InvariantCulture);

        string sql = $@"
    UPDATE [dbo].[ATTIVITA]
    SET DatFi = {datFi},
        OraFi = {oraFiStr},
        FineFase = -1,
        Aperto = 0
    WHERE APERTO = -1 AND IDOPTES = {idOptes};

    IF {idCelpro} > 0
    BEGIN
        UPDATE [dbo].[ALLARMI]
        SET APERTO = 0,
            DATFI = {datFi},
            ORAFI = {oraFiStr}
        WHERE IDCELPRO = {idCelpro} AND APERTO = -1;
    END

    UPDATE [dbo].[OPTES]
    SET STATO = 'E',
        DATEVA = {datFi}
    WHERE ID = {idOptes};

    SELECT 1 AS Rezultat;";

        string? raspuns = await _signalRService.ExecutaSqlCuRaspunsAsync(sql);
        return !string.IsNullOrWhiteSpace(raspuns) && !raspuns.StartsWith("EROARE_SQL");
    }

    public async Task<List<SparePart>> GetSparePartsAsync(string idOpsdlfas, string searchFilter = "", bool showAll = false)
    {
        var list = new List<SparePart>();
        string safeFilter = (searchFilter ?? string.Empty).Replace("'", "''").Trim().ToUpper();

        string filterCondition = string.IsNullOrEmpty(safeFilter)
            ? ""
            : $"AND (UPPER(a.CODICE) LIKE '%{safeFilter}%' OR UPPER(a.DESCR) LIKE '%{safeFilter}%')";

        string scopeCondition = showAll
            ? ""
            : "AND m.IDOPSDLFAS IS NOT NULL";

        string sql = $@"
            SELECT 
                CAST(ISNULL(m.QTINR, 0) AS INT) AS Qty,
                CAST(ISNULL(a.QTTGIAI1, 0) AS INT) AS Stock,
                TRIM(a.CODICE) AS Code,
                TRIM(a.DESCR) AS Name,
                a.ID AS IdArtico,
                ISNULL(m.ID, 0) AS IdOpsdlfasMat
            FROM SAMEC.dbo.ARTICO a
            LEFT JOIN SAMEC.dbo.OPSDLFASMAT m 
                ON a.ID = m.IDARTICO AND m.IDOPSDLFAS = {idOpsdlfas}
            WHERE a.TIPART = 'C' 
              AND a.IDGRUPPI = 63
              {scopeCondition}
              {filterCondition}
            ORDER BY ISNULL(m.QTINR, 0) DESC, a.CODICE";

        string jsonResponse = await _signalRService.ExecutaSqlCuRaspunsAsync(sql);
        if (string.IsNullOrWhiteSpace(jsonResponse)) return list;

        using var doc = System.Text.Json.JsonDocument.Parse(jsonResponse);
        if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Array) return list;

        foreach (var row in doc.RootElement.EnumerateArray())
        {
            int qty = row.TryGetProperty("Qty", out var qEl) && qEl.ValueKind == System.Text.Json.JsonValueKind.Number ? qEl.GetInt32() : 0;

            int stock = row.TryGetProperty("Stock", out var sEl) && sEl.ValueKind == System.Text.Json.JsonValueKind.Number ? sEl.GetInt32() : 0;

            list.Add(new SparePart
            {
                Quantity = qty,
                OriginalQuantity = qty,
                Code = row.TryGetProperty("Code", out var cEl) ? cEl.GetString() ?? string.Empty : string.Empty,
                Name = row.TryGetProperty("Name", out var nEl) ? nEl.GetString() ?? string.Empty : string.Empty,
                IdArtico = row.TryGetProperty("IdArtico", out var idAEl) && idAEl.ValueKind == System.Text.Json.JsonValueKind.Number ? idAEl.GetInt32() : 0,
                IdOpsdlfasMat = row.TryGetProperty("IdOpsdlfasMat", out var idMEl) && idMEl.ValueKind == System.Text.Json.JsonValueKind.Number ? idMEl.GetInt32() : 0,
                StockAvailable = stock
            });
        }

        return list;
    }

    public async Task<bool> SaveSparePartUsageAsync(string idOptes, string idOpsdlfas, string c, SparePart part)
    {
        if (!part.HasChanges) return true;

        // Diferența consumată față de ce era salvat anterior în baza de date
        int delta = part.Quantity - part.OriginalQuantity;

        string sqlMat;
        if (part.IdOpsdlfasMat > 0)
        {
            if (part.Quantity <= 0)
            {
                sqlMat = $"DELETE FROM SAMEC.dbo.OPSDLFASMAT WHERE ID = {part.IdOpsdlfasMat};";
            }
            else
            {
                sqlMat = $@"
            UPDATE SAMEC.dbo.OPSDLFASMAT
            SET QTINP = {part.QuantityDiff}, QTINR = {part.Quantity}
            WHERE ID = {part.IdOpsdlfasMat};";
            }
        }
        else
        {
            if (part.Quantity <= 0) return true;

            sqlMat = $@"
        INSERT INTO SAMEC.dbo.OPSDLFASMAT
            (IDOPTES, IDOPSDLFAS, IDATTIVITA IDARTICO, QTINP, QTINR)
        VALUES
            ({idOptes}, {idOpsdlfas}, {idOpsdlfas}, {part.IdArtico}, {part.Quantity}, {part.Quantity});";
        }

        // Actualizăm și stocul în ARTICO (înlocuiește QTAGIAI1 cu numele exact al coloanei tale dacă diferă)
        string sql = $@"
            {sqlMat}

            UPDATE SAMEC.dbo.ARTICO
            SET QTTGIAI1 = ISNULL(QTTGIAI1, 0) - ({delta})
            WHERE ID = {part.IdArtico};

            SELECT 1 AS OK;";

        string? raspuns = await _signalRService.ExecutaSqlCuRaspunsAsync(sql);

        if (!string.IsNullOrWhiteSpace(raspuns) && raspuns.StartsWith("EROARE_SQL"))
        {
            throw new Exception(raspuns);
        }

        part.StockAvailable -= delta;
        part.OriginalQuantity = part.Quantity;
        return true;
    }

    public async Task<List<SupportDocument>> GetDocumentsForOrderAsync(int idOptes)
    {
        var lista = new List<SupportDocument>();
        if (idOptes <= 0) return lista;

        string sql = $@"
        SELECT DISTINCT
            d.ID,
            TRIM(ISNULL(d.NOMDIS, '')) AS CaleFisier
        FROM SAMEC.dbo.DISEGNI d
        INNER JOIN SAMEC.dbo.RIDIBA r ON r.IDDOC = d.ID
        inner join Vardb on VARDB.iD = r.IDVARDB 
        INNER JOIN SAMEC.dbo.OPTES o ON o.IDARTICO = Vardb.IDARTICO
        WHERE o.ID = {idOptes}
          AND ISNULL(d.NOMDIS, '') <> ''";

        string? raspuns = await _signalRService.ExecutaSqlCuRaspunsAsync(sql);
        if (string.IsNullOrWhiteSpace(raspuns) || raspuns.StartsWith("EROARE_SQL"))
            return lista;

        try
        {
            var randuri = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(raspuns);
            if (randuri == null) return lista;

            foreach (var r in randuri)
            {
                int id = r.TryGetValue("ID", out var vId) && vId.TryGetInt32(out var idVal) ? idVal : 0;
                string cale = r.TryGetValue("CaleFisier", out var vCale) ? vCale.ToString().Trim() : "";
                // Înlocuiește '\' cu '/' înainte de Path.GetFileName ca să meargă și pe Android!
                string numeFisierBrut = Path.GetFileName(cale.Replace('\\', '/'));
                //string numeFisierBrut = Path.GetFileName(cale);

                // Eliminăm prefixul GUID din fața primului '_' (dacă există un GUID de 36 caractere urmat de '_')
                string numeCurat = numeFisierBrut;
                int indexUnderscore = numeFisierBrut.IndexOf('_');
                if (indexUnderscore == 36) // lungimea standard a unui GUID (ex: c8e9d52c-796b-4a12-...)
                {
                    numeCurat = numeFisierBrut.Substring(indexUnderscore + 1);
                }

                lista.Add(new SupportDocument
                {
                    Id = id,
                    Title = Path.GetFileNameWithoutExtension(numeCurat),
                    FileName = numeCurat,
                    ServerPath = cale
                });
            }

        }
        catch { }

        return lista;
    }

    public async Task<string?> DownloadPdfToLocalTempAsync(SupportDocument doc)
    {
        if (doc == null || string.IsNullOrWhiteSpace(doc.ServerPath))
            return null;

        string? base64 = await _signalRService.DescarcaFisierBase64Async(doc.ServerPath);
        if (string.IsNullOrWhiteSpace(base64) || base64.StartsWith("EROARE"))
            return null;

        byte[] pdfBytes = Convert.FromBase64String(base64);
        //string safeFileName = string.IsNullOrWhiteSpace(doc.FileName) ? $"doc_{doc.Id}.pdf" : doc.FileName;
        string rawName = string.IsNullOrWhiteSpace(doc.FileName) ? $"document_{doc.Id}.pdf" : doc.FileName;
        string safeFileName = Path.GetFileName(rawName.Replace('\\', '/'));

        // Folosim folderul intern privat al aplicației (corespunde cu <files-path> din file_paths.xml)
        string folderIntern = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string localPath = Path.Combine(folderIntern, safeFileName);

       // string localPath = Path.Combine(Path.GetTempPath(), safeFileName);

        await System.IO.File.WriteAllBytesAsync(localPath, pdfBytes);
        return localPath;
    }

    public async Task<string?> DownloadPdfViaHttpsAsync(SupportDocument doc)
    {
        if (doc == null || doc.Id <= 0) return null;
        string safeName = string.IsNullOrWhiteSpace(doc.FileName) ? $"document_{doc.Id}.pdf" : doc.FileName;
        string localPath = Path.Combine(Path.GetTempPath(), safeName);
        // 1.Verifică dacă fișierul există deja în cache și nu este gol(0 bytes)
    if (System.IO.File.Exists(localPath) && new FileInfo(localPath).Length > 0)
        {
            return localPath; // Îl returnează instant, fără să mai apeleze serverul!
        }

        var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (message, cert, chain, errors) => true
        };

        using var httpClient = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(30)
        };

        string url = $"https://192.168.1.226:8443/api/pdf/{doc.Id}";
        //string url = $"https://192.168.4.248:8443/api/pdf/{doc.Id}";
        var response = await httpClient.GetAsync(url);

        if (!response.IsSuccessStatusCode)
        {
            string detaliiEroare = await response.Content.ReadAsStringAsync();
            throw new Exception($"HTTP {(int)response.StatusCode} ({response.StatusCode}): {detaliiEroare}");
        }

        byte[] pdfBytes = await response.Content.ReadAsByteArrayAsync();
        

        string targetDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Directory.CreateDirectory(targetDir);
        await System.IO.File.WriteAllBytesAsync(localPath, pdfBytes);

        return localPath;
    }

    public async Task<string> GetNoteTextByAttivitaAsync(int idAttivita)
    {
        var note = await GetNoteByAttivitaAsync(idAttivita);
        return string.Join(Environment.NewLine, note
            .Where(n => !string.IsNullOrWhiteSpace(n.Nota))
            .Select(n => n.Nota!.Trim()));
    }

    /// <summary>
    /// Inserare note pentru activitate.
    /// int rezultat = await AddNotaInDbAsync(idAttivita, testoNota);
    /// </summary>
    public async Task<int> AddNotaInDbAsync(int idAttivita, string testoNota)
    {
        string notaCurata = (testoNota ?? string.Empty).Replace("'", "''");
        string sql = $@"INSERT INTO [dbo].[NOTE] ([IDPADRE], [RIGA], [NOTA])
        VALUES ({idAttivita}, -1, '{notaCurata}');
        SELECT CAST(SCOPE_IDENTITY() AS INT) AS NewNotaId;";

        string? raspuns = await _signalRService.ExecutaSqlCuRaspunsAsync(sql);

        if (string.IsNullOrWhiteSpace(raspuns) || raspuns.StartsWith("EROARE_SQL"))
        {
            throw new Exception(raspuns ?? "Nu s-a primit răspuns de la server.");
        }

        try
        {
            var randuri = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(raspuns);
            if (randuri != null && randuri.Count > 0 && randuri[0].TryGetValue("NewNotaId", out var vNewId))
            {
                return int.Parse(vNewId.ToString());
            }
        }
        catch { }

        return 0;
    }

    public class NotaItem
    {
        public int Id { get; set; }
        public int? IdPadre { get; set; }
        public int Riga { get; set; }
        public string? Nota { get; set; }
    }

    /// <summary>
    /// Recupera le note per una determinata attività.
    /// List<NotaItem> note = await GetNoteByAttivitaAsync(idAttivitaCurenta);
    /// </summary>
    public async Task<List<NotaItem>> GetNoteByAttivitaAsync(int idAttivita)
    {
        string sql = $@"SELECT [ID], [IDPADRE], [RIGA], [NOTA]
            FROM [dbo].[NOTE]
            WHERE [IDPADRE] = {idAttivita}
            ORDER BY [RIGA] ASC, [ID] ASC;";

        string? raspuns = await _signalRService.ExecutaSqlCuRaspunsAsync(sql);

        if (string.IsNullOrWhiteSpace(raspuns) || raspuns.StartsWith("EROARE_SQL"))
        {
            throw new Exception(raspuns ?? "Nu s-a primit răspuns de la server.");
        }

        var note = new List<NotaItem>();
        var randuri = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(raspuns);

        if (randuri == null)
        {
            return note;
        }

        foreach (var riga in randuri)
        {
            var item = new NotaItem();

            if (riga.TryGetValue("ID", out var vId) && vId.ValueKind == JsonValueKind.Number && vId.TryGetInt32(out int id))
                item.Id = id;

            if (riga.TryGetValue("IDPADRE", out var vIdPadre) && vIdPadre.ValueKind == JsonValueKind.Number && vIdPadre.TryGetInt32(out int idPadre))
                item.IdPadre = idPadre;

            if (riga.TryGetValue("RIGA", out var vRiga) && vRiga.ValueKind == JsonValueKind.Number && vRiga.TryGetInt32(out int numRiga))
                item.Riga = numRiga;

            if (riga.TryGetValue("NOTA", out var vNota) && vNota.ValueKind == JsonValueKind.String)
                item.Nota = vNota.GetString()?.TrimEnd();

            note.Add(item);
        }

        return note;
    }
}

