using System;
using System.Net.Http;
using System.Threading.Tasks;
using CalypsoMobile.Models;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace CalypsoMobile.Services;

public class SignalRService
{
    private HubConnection? _conexiuneHub;
    private readonly string _serverUrl = "https://192.168.1.226:8443/chathub";
    //private readonly string _serverUrl = "https://192.168.4.248:8443/chathub";
    
    // Evenimente prin care notificăm MainViewModel-ul (UI-ul)
    public event Action<string, string>? OnMesajNouPrimit;
    public event Action<string, string>? OnRezultatComandaPrimit;
    public event Action<string>? OnStatusSchimbat;
    // 1. Adaugă acest eveniment sus, lângă celelalte evenimente din SignalRService.cs
    public event Action<bool>? OnStareConexiuneSchimbata;
    public bool EsteConectat => _conexiuneHub?.State == HubConnectionState.Connected;
    private TaskCompletionSource<string>? _asteptareRaspunsSql;
    private readonly SemaphoreSlim _semaforSql = new(1, 1);
    public async Task ConectareAsync()
    {
        if (_conexiuneHub != null && _conexiuneHub.State != HubConnectionState.Disconnected)
            return;

        _conexiuneHub = new HubConnectionBuilder()
            .WithUrl(_serverUrl, HttpTransportType.LongPolling, options =>
            {
                options.HttpMessageHandlerFactory = handler =>
                {
                    if (handler is HttpClientHandler clientHandler)
                    {
                        clientHandler.ServerCertificateCustomValidationCallback =
                            (message, cert, chain, errors) => true;
                    }
                    return handler;
                };
            })
            .WithAutomaticReconnect()
            .Build();
        // Monitorizare automată la pierderea sau refacerea conexiunii
        _conexiuneHub.Closed += async (error) =>
        {
            OnStareConexiuneSchimbata?.Invoke(false);
            OnStatusSchimbat?.Invoke("Deconectat");
            await Task.CompletedTask;
        };

        _conexiuneHub.Reconnecting += (error) =>
        {
            OnStareConexiuneSchimbata?.Invoke(false);
            OnStatusSchimbat?.Invoke("Se reconectează...");
            return Task.CompletedTask;
        };

        _conexiuneHub.Reconnected += (connectionId) =>
        {
            OnStareConexiuneSchimbata?.Invoke(true);
            OnStatusSchimbat?.Invoke("Online");
            return Task.CompletedTask;
        };
        _conexiuneHub.On<string, string>("MesajNouPrimit", (expeditor, mesaj) =>
        {
            OnMesajNouPrimit?.Invoke(expeditor, mesaj);
        });

        // În metoda ConectareAsync(), în handler-ul pentru "RezultatComanda":
        _conexiuneHub.On<string, string>("RezultatComanda", (tipComanda, rezultat) =>
        {
            if (tipComanda == "EXECUTASQL" && _asteptareRaspunsSql != null && !_asteptareRaspunsSql.Task.IsCompleted)
            {
                _asteptareRaspunsSql.TrySetResult(rezultat);
            }
            else if (tipComanda == "CITESTEFISIER" && _asteptareFisier != null && !_asteptareFisier.Task.IsCompleted)
            {
                _asteptareFisier.TrySetResult(rezultat);
            }
            OnRezultatComandaPrimit?.Invoke(tipComanda, rezultat);
        });

        try
        {
            await _conexiuneHub.StartAsync();
            OnStareConexiuneSchimbata?.Invoke(true);
            //OnStatusSchimbat?.Invoke("🟢 ONLINE (SignalR)");
        }
        catch (Exception ex)
        {
            OnStareConexiuneSchimbata?.Invoke(false);
           // OnStatusSchimbat?.Invoke($"🔴 Eroare conectare: {ex.Message}");
        }
    }

    public async Task TrimiteChatAsync(string expeditor, string textMesaj)
    {
        if (!EsteConectat || _conexiuneHub == null)
        {
            OnStatusSchimbat?.Invoke("⚠️ Deconectat de la server!");
            return;
        }

        var pachet = new CerereComanda
        {
            Expeditor = expeditor,
            TipComanda = "CHAT",
            TextComanda = textMesaj,
            DataOraProgramata = DateTime.Now
        };

        await _conexiuneHub.InvokeAsync("TrimiteComandaServer", pachet);
    }

    public async Task ExecutaSqlAsync(string scriptSql, DateTime? dataOraProgramata = null)
    {
        if (!EsteConectat || _conexiuneHub == null)
        {
            OnStatusSchimbat?.Invoke("⚠️ Nu ești conectat pentru SQL!");
            return;
        }

        var pachetSql = new CerereComanda
        {
            Expeditor = "Operator Mobil",
            TipComanda = "EXECUTASQL",
            TextComanda = scriptSql,
            DataOraProgramata = dataOraProgramata ?? DateTime.Now
        };

        await _conexiuneHub.InvokeAsync("TrimiteComandaServer", pachetSql);
    }
    public async Task ForteazaReconectareAsync()
    {
        if (EsteConectat)
        {
            OnStatusSchimbat?.Invoke("Deja conectat!");
            return;
        }

        OnStatusSchimbat?.Invoke("Reconectare...");

        try
        {
            if (_conexiuneHub != null)
            {
                await _conexiuneHub.StopAsync();
                await _conexiuneHub.StartAsync();
                OnStareConexiuneSchimbata?.Invoke(true);
                OnStatusSchimbat?.Invoke("Online");
            }
        }
        catch
        {
            OnStareConexiuneSchimbata?.Invoke(false);
            OnStatusSchimbat?.Invoke("Offline (Apasă pt retry)");
        }
    }
    /// <summary>
    /// Trimite o comandă de execuție SQL către serverul central.
    /// </summary>
    /// <param name="scriptSql">Codul SQL care se dorește a fi rulat pe server (ex: UPDATE, INSERT, SELECT)</param>
    /// <param name="dataOraProgramata">Opțional: Data și ora la care serverul ar trebui să execute comanda. Dacă este null, se execută instant.</param>
    public async Task TrimiteComandaSqlCatreServerAsync(string scriptSql, DateTime? dataOraProgramata = null)
    {
        // 1. Validăm inputul scriptului
        if (string.IsNullOrWhiteSpace(scriptSql))
        {
            OnStatusSchimbat?.Invoke("⚠️ Scriptul SQL nu poate fi gol!");
            return;
        }

        // 2. Verificăm starea conexiunii SignalR cu serverul
        if (_conexiuneHub == null || _conexiuneHub.State != HubConnectionState.Connected)
        {
            OnStatusSchimbat?.Invoke("🔴 Deconectat! Nu se poate trimite SQL.");
            return;
        }

        try
        {
            // 3. Împachetăm scriptul în structura flexibilă recunoscută de server
            var pachetSql = new CerereComanda
            {
                Expeditor = "Administrator Mobil",
                TipComanda = "EXECUTASQL",
                TextComanda = scriptSql,
                DataOraProgramata = dataOraProgramata ?? DateTime.Now
            };

            // 4. Expediem structura payload către metoda centrală a serverului
            await _conexiuneHub.InvokeAsync("TrimiteComandaServer", pachetSql);

            // 5. Informăm interfața locală de preluarea cu succes a cererii
            if (dataOraProgramata.HasValue && dataOraProgramata.Value > DateTime.Now)
            {
                OnStatusSchimbat?.Invoke($"⏳ SQL programat pentru {dataOraProgramata.Value:HH:mm:ss}");
            }
            else
            {
                // Trimitem o notificare către lista de mesaje din MainViewModel
                OnMesajNouPrimit?.Invoke("Sistem Local", "Se solicită execuție SQL imediată...");
                OnStatusSchimbat?.Invoke("✅ Cerere SQL trimisă!");
            }
        }
        catch (Exception ex)
        {
            OnStatusSchimbat?.Invoke($"🔴 Eroare SQL: {ex.Message}");
        }
    }
    /// <summary>
    /// Trimite orice interogare SQL către server și așteaptă direct răspunsul (cu timeout de 10 secunde).
    /// </summary>
    public async Task<string?> ExecutaSqlCuRaspunsAsync(string scriptSql, int timeoutSecunde = 20)
    {
        if (string.IsNullOrWhiteSpace(scriptSql))
        {
            OnStatusSchimbat?.Invoke("⚠️ Scriptul SQL este gol!");
            return null;
        }

        if (_conexiuneHub == null || _conexiuneHub.State != HubConnectionState.Connected)
        {
            OnStatusSchimbat?.Invoke("🔴 Deconectat de la server!");
            return null;
        }

        // Așteptăm rândul dacă o altă interogare SQL este deja în desfășurare
        await _semaforSql.WaitAsync();

        try
        {
            _asteptareRaspunsSql = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

            var pachetSql = new CerereComanda
            {
                Expeditor = "Operator Mobil",
                TipComanda = "EXECUTASQL",
                TextComanda = scriptSql,
                DataOraProgramata = DateTime.UtcNow
            };

            await _conexiuneHub.InvokeAsync("TrimiteComandaServer", pachetSql);

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSecunde));
            using (cts.Token.Register(() => _asteptareRaspunsSql.TrySetCanceled()))
            {
                return await _asteptareRaspunsSql.Task;
            }
        }
        catch (TaskCanceledException)
        {
            OnStatusSchimbat?.Invoke("⏳ Serverul nu a răspuns la timp (Timeout SQL).");
            return null;
        }
        catch (Exception ex)
        {
            OnStatusSchimbat?.Invoke($"🔴 Eroare SQL: {ex.Message}");
            return null;
        }
        finally
        {
            _semaforSql.Release();
        }
    }

    private TaskCompletionSource<string>? _asteptareFisier;

  
// Metodă nouă pentru descărcarea PDF-ului în format Base64:
public async Task<string?> DescarcaFisierBase64Async(string caleServer, int timeoutSecunde = 30)
{
    if (string.IsNullOrWhiteSpace(caleServer) || !EsteConectat || _conexiuneHub == null)
        return null;

    await _semaforSql.WaitAsync();
    try
    {
        _asteptareFisier = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

        var pachet = new CerereComanda
        {
            Expeditor = "Operator Mobil",
            TipComanda = "CITESTEFISIER",
            TextComanda = caleServer,
            DataOraProgramata = DateTime.UtcNow
        };

        await _conexiuneHub.InvokeAsync("TrimiteComandaServer", pachet);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSecunde));
        using (cts.Token.Register(() => _asteptareFisier.TrySetCanceled()))
        {
            return await _asteptareFisier.Task;
        }
    }
    catch
    {
        return null;
    }
    finally
    {
        _semaforSql.Release();
    }
}

}
