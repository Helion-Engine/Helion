namespace Helion.Resources.Definitions.Compatibility.Subsectors;

public class SubsectorSetDefinition(int subsectorId, int sectorId) : ISubsectorDefinition
{
    public int Id { get; } = subsectorId;
    public int SectorId { get; } = sectorId;
}
