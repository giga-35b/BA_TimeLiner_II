namespace BATL2.Core.Domain;

public enum StudentPositionKind
{
    Striker = 0,
    Special = 1,

    // Legacy enum names remain readable for old JSON files and source compatibility.
    Front = Striker,
    Back = Special
}
