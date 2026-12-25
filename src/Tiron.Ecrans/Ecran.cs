using Microsoft.AspNetCore.Components;

namespace Tiron.Ecrans;

/// <summary>Un écran qui se redessine quand l'atelier change.</summary>
public abstract class Ecran : ComponentBase, IDisposable
{
    [Inject] protected Atelier Atelier { get; set; } = null!;
    [Inject] protected Messages Messages { get; set; } = null!;
    [Inject] protected IAppareil Appareil { get; set; } = null!;
    [Inject] protected NavigationManager Navigation { get; set; } = null!;
    [Inject] protected Script Script { get; set; } = null!;

    protected override void OnInitialized() => Atelier.Change += SurChangement;
    void SurChangement() => InvokeAsync(() => { Changer(); StateHasChanged(); });
    protected virtual void Changer() { }
    public virtual void Dispose() { Atelier.Change -= SurChangement; GC.SuppressFinalize(this); }
}
