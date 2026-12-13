using System;
using Turbo.Primitives.Pets;
using Turbo.Primitives.Pets.Snapshots;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Logic.Avatars;
using Turbo.Primitives.Rooms.Snapshots.Avatars;

namespace Turbo.Rooms.Object.Avatars.Pet;

/// <summary>
/// A pet standing in a room. Built from the persisted snapshot on placement or room activation;
/// the room mutates the live stats and rebuilds the snapshot when the pet is picked up or
/// flushed to the database.
/// </summary>
public sealed class RoomPetAvatar : RoomAvatar<IRoomPet, IRoomPetLogic, IRoomPetContext>, IRoomPet
{
    public override RoomObjectType AvatarType { get; } = RoomObjectType.Pet;

    public required int PetId { get; init; }
    public required PlayerId OwnerId { get; init; }

    /// <summary>The owner's name as the room knows it; renamed with the owner (<see cref="SetOwnerName"/>).</summary>
    public required string OwnerName { get; set; }
    public required RoomId RoomId { get; init; }
    public required DateTime CreatedAtUtc { get; init; }
    public PetFigureSnapshot PetFigure { get; private set; } = default!;
    public int Level { get; private set; }
    public int Experience { get; private set; }
    public int Energy { get; private set; }
    public int Nutrition { get; private set; }
    public int Respect { get; private set; }
    public int RarityLevel { get; init; }
    public bool HasSaddle { get; private set; }
    public int? SaddleDefinitionId { get; private set; }
    public bool AnyoneCanRide { get; private set; }
    public bool HasBreedingPermission { get; private set; }
    public bool HasBred { get; private set; }
    public DateTime WateredAtUtc { get; private set; }
    public DateTime? HarvestedAtUtc { get; private set; }
    public RoomObjectId RiderObjectId { get; private set; } = -1;
    public RoomObjectId PendingRiderObjectId { get; set; } = -1;
    public string Posture { get; private set; } = PetPostures.STAND;
    public bool CanBreed { get; private set; }
    public bool CanHarvest { get; private set; }
    public bool CanRevive { get; private set; }

    public bool IsSilenced { get; set; }
    public bool IsFreeRoaming { get; set; } = true;
    public RoomObjectId FollowObjectId { get; set; } = -1;
    public int FollowBlockedTileIdx { get; set; } = -1;
    public long FollowRetryAtMs { get; set; }
    public int FollowOffset { get; set; }
    public RoomObjectId TargetItemId { get; set; } = -1;
    public long NextActionAtMs { get; set; }
    public long ActionExpiresAtMs { get; set; }
    public DateTime? EnergyDecayDueUtc { get; set; }
    public DateTime? NutritionDecayDueUtc { get; set; }

    public int TypeId => PetFigure.TypeId;

    /// <summary>
    /// A pet sits on whatever it stands on. The client draws an avatar at its tile height plus
    /// the posture's height, and the base's default of 0.5 is a person's seat on the floor; a pet
    /// given it hovered half a tile up. A seat or a nest still passes its own height.
    /// </summary>
    public override void Sit(
        bool flag = true,
        Altitude? height = null,
        Rotation? rot = null,
        bool canStandUp = true
    ) => base.Sit(flag, height ?? Altitude.Zero, rot, canStandUp);

    /// <summary>Lies on whatever it stands on, as <see cref="Sit"/>.</summary>
    public override void Lay(bool flag = true, Altitude? height = null, Rotation? rot = null) =>
        base.Lay(flag, height ?? Altitude.Zero, rot);

    public bool IsMonsterplant => PetTypes.IsMonsterplant(PetFigure.TypeId);
    public bool IsRiding => RiderObjectId > 0;

    public void SetOwnerName(string ownerName) => OwnerName = ownerName;

    public static RoomPetAvatar FromSnapshot(RoomObjectId objectId, PetSnapshot snapshot)
    {
        var pet = new RoomPetAvatar
        {
            ObjectId = objectId,
            PetId = snapshot.Id,
            OwnerId = snapshot.OwnerId,
            OwnerName = snapshot.OwnerName,
            RoomId = snapshot.RoomId ?? -1,
            CreatedAtUtc = snapshot.CreatedAtUtc,
            RarityLevel = snapshot.RarityLevel,
            PetFigure = snapshot.Figure,
            Level = snapshot.Level,
            Experience = snapshot.Experience,
            Energy = snapshot.Energy,
            Nutrition = snapshot.Nutrition,
            Respect = snapshot.Respect,
            HasSaddle = snapshot.HasSaddle,
            SaddleDefinitionId = snapshot.HasSaddle ? snapshot.SaddleDefinitionId : null,
            AnyoneCanRide = snapshot.AnyoneCanRide,
            HasBreedingPermission = snapshot.HasBreedingPermission,
            HasBred = snapshot.HasBred,
            WateredAtUtc = snapshot.WateredAtUtc,
            HarvestedAtUtc = snapshot.HarvestedAtUtc,
            EnergyDecayDueUtc = snapshot.EnergyDecayDueUtc,
            NutritionDecayDueUtc = snapshot.NutritionDecayDueUtc,
        };

        pet.Name = snapshot.Name;
        pet.SetPosition(snapshot.X, snapshot.Y);
        pet.SetPositionZ(snapshot.Z);
        pet.SetRotation(snapshot.Rotation);

        return pet;
    }

    public void SetName(string name)
    {
        Name = name;

        MarkDirty();
    }

    public void SetPetFigure(PetFigureSnapshot figure)
    {
        PetFigure = figure;
        Figure = Primitives.Pets.PetFigure.ToFigureString(figure);

        MarkDirty();
    }

    public void SetLevel(int level)
    {
        Level = level;

        MarkDirty();
    }

    public void SetExperience(int experience) => Experience = Math.Max(0, experience);

    public void SetEnergy(int energy) => Energy = Math.Max(0, energy);

    public void SetNutrition(int nutrition) => Nutrition = Math.Max(0, nutrition);

    public void SetRespect(int respect) => Respect = Math.Max(0, respect);

    public void SetSaddle(bool hasSaddle, int? saddleDefinitionId)
    {
        HasSaddle = hasSaddle;
        SaddleDefinitionId = hasSaddle ? saddleDefinitionId : null;

        MarkDirty();
    }

    public void SetAnyoneCanRide(bool anyoneCanRide) => AnyoneCanRide = anyoneCanRide;

    public void SetBreedingPermission(bool hasPermission)
    {
        HasBreedingPermission = hasPermission;

        MarkDirty();
    }

    public void SetRider(RoomObjectId riderObjectId)
    {
        RiderObjectId = riderObjectId;

        MarkDirty();
    }

    public void SetPosture(string posture)
    {
        Posture = posture;

        MarkDirty();
    }

    public void SetWateredAt(DateTime wateredAtUtc) => WateredAtUtc = wateredAtUtc;

    public void SetHarvestedAt(DateTime? harvestedAtUtc) => HarvestedAtUtc = harvestedAtUtc;

    public void SetHasBred(bool hasBred) => HasBred = hasBred;

    /// <summary>The context-menu flags the room derives from stats and config.</summary>
    public void SetFlags(bool canBreed, bool canHarvest, bool canRevive)
    {
        if (CanBreed == canBreed && CanHarvest == canHarvest && CanRevive == canRevive)
            return;

        CanBreed = canBreed;
        CanHarvest = canHarvest;
        CanRevive = canRevive;

        MarkDirty();
    }

    public PetSnapshot GetPetSnapshot() =>
        new()
        {
            Id = PetId,
            OwnerId = OwnerId,
            OwnerName = OwnerName,
            RoomId = RoomId,
            Name = Name,
            Figure = PetFigure,
            Level = Level,
            Experience = Experience,
            Energy = Energy,
            Nutrition = Nutrition,
            Respect = Respect,
            RarityLevel = RarityLevel,
            HasSaddle = HasSaddle,
            AnyoneCanRide = AnyoneCanRide,
            HasBreedingPermission = HasBreedingPermission,
            X = X,
            Y = Y,
            Z = Z,
            Rotation = Rotation,
            CreatedAtUtc = CreatedAtUtc,
            WateredAtUtc = WateredAtUtc,
            HarvestedAtUtc = HarvestedAtUtc,
            EnergyDecayDueUtc = EnergyDecayDueUtc,
            NutritionDecayDueUtc = NutritionDecayDueUtc,
            SaddleDefinitionId = SaddleDefinitionId,
            HasBred = HasBred,
        };

    protected override RoomPetAvatarSnapshot BuildSnapshot()
    {
        return new()
        {
            AvatarType = AvatarType,
            WebId = PetId,
            Name = Name,
            Motto = Motto,
            Figure = Primitives.Pets.PetFigure.ToFigureString(PetFigure),
            ObjectId = ObjectId,
            X = X,
            Y = Y,
            Z = Z,
            BodyRotation = Rotation,
            HeadRotation = HeadRotation,
            JumpPower = JumpPower,
            Status = BuildStatusString(),
            DanceType = DanceType,
            EffectId = ShownEffectId,
            IsIdle = IsIdle,
            SubType = PetFigure.TypeId,
            OwnerId = OwnerId,
            OwnerName = OwnerName,
            RarityLevel = RarityLevel,
            HasSaddle = HasSaddle,
            IsRiding = IsRiding,
            CanBreed = CanBreed,
            CanHarvest = CanHarvest,
            CanRevive = CanRevive,
            HasBreedingPermission = HasBreedingPermission,
            PetLevel = Level,
            PetPosture = Posture,
        };
    }
}
