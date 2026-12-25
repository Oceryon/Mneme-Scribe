using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Tiron.Ecrans;

/// <summary>Les feuilles ouvertes, pour que le bouton retour du téléphone ferme la dernière.</summary>
public sealed class Feuilles
{
    readonly List<Func<Task>> _fermetures = [];
    public bool Ouverte => _fermetures.Count > 0;
    public void Poser(Func<Task> fermer) { Retirer(fermer); _fermetures.Add(fermer); }
    public void Retirer(Func<Task> fermer) => _fermetures.Remove(fermer);
    public Task FermerLaDerniere() => _fermetures.LastOrDefault()?.Invoke() ?? Task.CompletedTask;
}

/// <summary>Le petit message du bas, avec de quoi revenir en arrière.</summary>
public sealed class Messages
{
    int _numero;
    Func<Task>? _faire;
    public event Action? Change;
    public string? Texte { get; private set; }
    public string? Action { get; private set; }

    public void Dire(string texte, string? action = null, Func<Task>? faire = null)
    {
        (Texte, Action, _faire) = (texte, action, faire);
        _ = Oublier(++_numero, action is null ? 4000 : 8000);
        Change?.Invoke();
    }

    public async Task Faire() { var f = _faire; Fermer(); if (f is not null) await f(); }
    public void Fermer() { _numero++; (Texte, Action, _faire) = (null, null, null); Change?.Invoke(); }
    async Task Oublier(int numero, int delai) { await Task.Delay(delai); if (numero == _numero) Fermer(); }
}

/// <summary>Le pont vers tiron.js.</summary>
public sealed class Script(IJSRuntime js) : IAsyncDisposable
{
    Task<IJSObjectReference>? _module;
    Task<IJSObjectReference> Module => _module ??= js.InvokeAsync<IJSObjectReference>("import", "./_content/Tiron.Ecrans/tiron.js").AsTask();
    public async Task Appeler(string fonction, params object?[] arguments) => await (await Module).InvokeVoidAsync(fonction, arguments);
    public async ValueTask DisposeAsync()
    {
        try { if (_module is not null) await (await _module).DisposeAsync(); } catch (JSDisconnectedException) { }
    }
}

public static class Installation
{
    /// <summary>
    /// Tout ce que les écrans attendent ; l'hôte ajoute son IAppareil. L'atelier est unique : la page peut se charger deux fois
    /// au premier lancement, et une écoute doit survivre à celle qui l'affiche.
    /// </summary>
    public static IServiceCollection AjouterTiron(this IServiceCollection services) => services
        .AddSingleton<Atelier>().AddSingleton<Feuilles>().AddScoped<Messages>().AddScoped<Script>();
}
