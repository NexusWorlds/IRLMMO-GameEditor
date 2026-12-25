using IRLMMO.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Infrastructure.Data.Configurations;

internal static class CharacterWorldModelConfiguration
{
    internal static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CompanionDefinitionEntity>(entity =>
        {
            entity.ToTable("companion_definitions");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.DisplayName).HasColumnName("display_name");
            entity.Property(x => x.Description).HasColumnName("description");
            // Companion definitions use unique storage keys. All projections give clients the existing sprite key.
            entity.Property(x => x.VisualAssetKey).HasColumnName("visual_asset_key")
                .HasConversion(key => key, key => IRLMMO.Core.Gameplay.LayerLabPetPacks.ClientArt(key));
            entity.Property(x => x.CompanionRole).HasColumnName("companion_role");
            entity.Property(x => x.IsCombatCapable).HasColumnName("is_combat_capable");
            entity.Property(x => x.IsStarter).HasColumnName("is_starter");
            entity.Property(x => x.IsEnabled).HasColumnName("is_enabled");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            entity.HasIndex(x => x.VisualAssetKey).IsUnique();
        });

        modelBuilder.Entity<CharacterCompanionEntity>(entity =>
        {
            entity.ToTable("character_companions");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(x => x.CharacterId).HasColumnName("character_id");
            entity.Property(x => x.CompanionDefinitionId).HasColumnName("companion_definition_id");
            entity.Property(x => x.CustomName).HasColumnName("custom_name");
            entity.Property(x => x.IsActive).HasColumnName("is_active");
            entity.Property(x => x.BondLevel).HasColumnName("bond_level");
            entity.Property(x => x.TrainingLevel).HasColumnName("training_level");
            entity.Property(x => x.AcquiredAt).HasColumnName("acquired_at");
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            entity.HasIndex(x => new { x.CharacterId, x.CompanionDefinitionId }).IsUnique();
            entity.HasOne<CharacterEntity>().WithMany().HasForeignKey(x => x.CharacterId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<CompanionDefinitionEntity>().WithMany().HasForeignKey(x => x.CompanionDefinitionId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CharacterWorldStateEntity>(entity =>
        {
            entity.ToTable("character_world_states");
            entity.HasKey(x => x.CharacterId);
            entity.Property(x => x.CharacterId).HasColumnName("character_id").ValueGeneratedNever();
            entity.Property(x => x.WorldState).HasColumnName("world_state");
            entity.Property(x => x.ActiveEncounterId).HasColumnName("active_encounter_id");
            entity.Property(x => x.ActiveCompanionId).HasColumnName("active_companion_id");
            entity.Property(x => x.ActiveHomeInstanceId).HasColumnName("active_home_instance_id");
            entity.Property(x => x.HomeRole).HasColumnName("home_role");
            entity.Property(x => x.LifeState).HasColumnName("life_state");
            entity.Property(x => x.GhostSince).HasColumnName("ghost_since");
            entity.Property(x => x.VeilGraceExpiresAt).HasColumnName("veil_grace_expires_at");
            entity.Property(x => x.GhostAnchorLatitude).HasColumnName("ghost_anchor_latitude");
            entity.Property(x => x.GhostAnchorLongitude).HasColumnName("ghost_anchor_longitude");
            entity.Property(x => x.VeilkeeperCalledAt).HasColumnName("veilkeeper_called_at");
            entity.Property(x => x.CalledVeilkeeperLatitude).HasColumnName("called_veilkeeper_latitude");
            entity.Property(x => x.CalledVeilkeeperLongitude).HasColumnName("called_veilkeeper_longitude");
            entity.Property(x => x.SelfRevivalUsedForGhostSince).HasColumnName("self_revival_used_for_ghost_since");
            entity.Property(x => x.StateVersion).HasColumnName("state_version");
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            entity.Property(x => x.RowVersion).HasColumnName("row_version").IsConcurrencyToken();
            entity.HasOne<CharacterEntity>().WithOne().HasForeignKey<CharacterWorldStateEntity>(x => x.CharacterId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<CharacterCompanionEntity>().WithMany().HasForeignKey(x => x.ActiveCompanionId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<CombatEncounterEntity>()
                .WithMany()
                .HasForeignKey(x => x.ActiveEncounterId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<HomeInstanceEntity>()
                .WithMany()
                .HasForeignKey(x => x.ActiveHomeInstanceId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<CharacterVitalsStateEntity>(entity =>
        {
            entity.ToTable("character_vitals_states");
            entity.HasKey(x => x.CharacterId);
            entity.Property(x => x.CharacterId).HasColumnName("character_id").ValueGeneratedNever();
            entity.Property(x => x.CurrentHealth).HasColumnName("current_health").HasPrecision(14, 2);
            entity.Property(x => x.MaximumHealth).HasColumnName("maximum_health").HasPrecision(14, 2);
            entity.Property(x => x.CurrentMana).HasColumnName("current_mana").HasPrecision(14, 2);
            entity.Property(x => x.MaximumMana).HasColumnName("maximum_mana").HasPrecision(14, 2);
            entity.Property(x => x.ClassPetCurrentHealth).HasColumnName("class_pet_current_health").HasPrecision(14, 2);
            entity.Property(x => x.ClassPetMaximumHealth).HasColumnName("class_pet_maximum_health").HasPrecision(14, 2);
            entity.Property(x => x.HunterCompanionVitalsJson).HasColumnName("hunter_companion_vitals").HasColumnType("jsonb");
            entity.Property(x => x.LastRecoveredAt).HasColumnName("last_recovered_at");
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            entity.Property(x => x.RowVersion).HasColumnName("row_version").IsConcurrencyToken();
            entity.HasOne<CharacterEntity>().WithOne().HasForeignKey<CharacterVitalsStateEntity>(x => x.CharacterId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CharacterTimedEffectEntity>(entity =>
        {
            entity.ToTable("character_timed_effects");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(x => x.TargetCharacterId).HasColumnName("target_character_id");
            entity.Property(x => x.SourceCharacterId).HasColumnName("source_character_id");
            entity.Property(x => x.EffectDefinitionId).HasColumnName("effect_definition_id");
            entity.Property(x => x.Strength).HasColumnName("strength").HasPrecision(10, 4);
            entity.Property(x => x.StartedAt).HasColumnName("started_at");
            entity.Property(x => x.ExpiresAt).HasColumnName("expires_at");
            entity.Property(x => x.StateJson).HasColumnName("state_json").HasColumnType("jsonb");
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            entity.Property(x => x.RowVersion).HasColumnName("row_version").IsConcurrencyToken();
            entity.HasIndex(x => new { x.TargetCharacterId, x.EffectDefinitionId }).IsUnique();
            entity.HasIndex(x => x.ExpiresAt);
            entity.HasOne<CharacterEntity>().WithMany().HasForeignKey(x => x.TargetCharacterId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<CharacterEntity>().WithMany().HasForeignKey(x => x.SourceCharacterId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<WorldRevivalOfferEntity>(entity =>
        {
            entity.ToTable("world_revival_offers");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(x => x.ReviverCharacterId).HasColumnName("reviver_character_id");
            entity.Property(x => x.TargetCharacterId).HasColumnName("target_character_id");
            entity.Property(x => x.TargetGhostSince).HasColumnName("target_ghost_since");
            entity.Property(x => x.Method).HasColumnName("method");
            entity.Property(x => x.ItemDefinitionId).HasColumnName("item_definition_id");
            entity.Property(x => x.ClassId).HasColumnName("class_id");
            entity.Property(x => x.ClassAbilityId).HasColumnName("class_ability_id");
            entity.Property(x => x.Status).HasColumnName("status");
            entity.Property(x => x.ClientActionId).HasColumnName("client_action_id");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.Property(x => x.ExpiresAt).HasColumnName("expires_at");
            entity.Property(x => x.AcceptedAt).HasColumnName("accepted_at");
            entity.Property(x => x.ChannelEndsAt).HasColumnName("channel_ends_at");
            entity.Property(x => x.ResolvedAt).HasColumnName("resolved_at");
            entity.Property(x => x.ResolutionCode).HasColumnName("resolution_code");
            entity.Property(x => x.StateVersion).HasColumnName("state_version");
            entity.Property(x => x.RowVersion).HasColumnName("row_version").IsConcurrencyToken();
            entity.HasIndex(x => new { x.ReviverCharacterId, x.ClientActionId }).IsUnique();
            entity.HasIndex(x => new { x.TargetCharacterId, x.Status, x.ExpiresAt });
            entity.HasIndex(x => new { x.ReviverCharacterId, x.Status, x.ExpiresAt });
            entity.HasOne<CharacterEntity>().WithMany().HasForeignKey(x => x.ReviverCharacterId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<CharacterEntity>().WithMany().HasForeignKey(x => x.TargetCharacterId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<ItemDefinitionEntity>().WithMany().HasForeignKey(x => x.ItemDefinitionId).OnDelete(DeleteBehavior.Restrict);
        });

    }
}
