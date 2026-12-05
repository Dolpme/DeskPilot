namespace DeskPilot.Installer;

/// <summary>Reversible shell effects participating in an installation commit.</summary>
public interface IInstallationIntegration
{
    void Apply(string directory);
    void Rollback();
}
