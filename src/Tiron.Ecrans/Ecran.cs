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
    // Écran éteint, redessiner ne sert à rien : l'atelier prévient à nouveau quand on revient.
    void SurChangement() { if (Atelier.Visible) InvokeAsync(() => { Changer(); StateHasChanged(); }); }
    protected virtual void Changer() { }
    public virtual void Dispose() { Atelier.Change -= SurChangement; GC.SuppressFinalize(this); }
}
