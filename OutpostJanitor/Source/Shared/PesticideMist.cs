#nullable enable
using System;
using System.Linq;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace OutpostJanitor
{
    /// <summary>
    /// A side effect of the pesticide can: people caught in the spray get a little psychosis, while the
    /// "Pesticide spray gives people mild psychosis" setting is on.
    ///
    /// The spray itself is the can's RepairTool, which only passes what it hits on to the item's status effects, and a status
    /// effect can't be switched on and off by a setting. So this component traces the spray separately, the same way the
    /// RepairTool aims it: from the nozzle, along the can's direction, as far as the spray reaches, stopping at walls.
    /// It runs wherever the game simulates someone using the can (the server sees every player's use). The affliction is only
    /// applied on the server or in single player, and the game syncs it to everyone.
    /// </summary>
    public sealed class PesticideMist : ItemComponent
    {
        [Serialize("psychosis", IsPropertySaveable.No, description: "The affliction people caught in the spray get.")]
        public string Affliction { get; set; } = "psychosis";

        [Serialize(2.0f, IsPropertySaveable.No, description: "How much of the affliction per second of being sprayed.")]
        public float StrengthPerSecond { get; set; } = 2.0f;

        [Serialize(25.0f, IsPropertySaveable.No, description: "The spray never pushes the affliction above this (out of 100); the rest is up to the person.")]
        public float MaxStrength { get; set; } = 25.0f;

        [Serialize(40.0f, IsPropertySaveable.No, description: "How wide the spray is: people within this many pixels of its path get a dose.")]
        public float Width { get; set; } = 40.0f;

        private AfflictionPrefab? afflictionPrefab;

        public PesticideMist(Item item, ContentXElement element) : base(item, element) { }

        /// <summary>Called every frame the can is used (after the RepairTool, which does the actual spraying).</summary>
        public override bool Use(float deltaTime, Character? character = null)
        {
            if (character == null || !JanitorUtils.HasAuthority) { return false; }
            if (!(JanitorPlugin.PesticidePsychosis?.Value ?? true)) { return false; }
            try
            {
                foreach (Character person in JanitorUtils.PeopleInSpray(item, character, Width))
                {
                    Dose(person, deltaTime);
                }
            }
            catch (Exception e)
            {
                JanitorSafety.LogOnce("[Outpost Janitor] Error while applying the pesticide's side effect.", e);
            }
            //nothing for the game to do on our behalf (no status effects, sounds or particles of our own)
            return false;
        }

        private void Dose(Character person, float deltaTime)
        {
            if (afflictionPrefab == null && !AfflictionPrefab.Prefabs.TryGet(Affliction.ToIdentifier(), out afflictionPrefab)) { return; }
            if (afflictionPrefab == null) { return; }
            float current = person.CharacterHealth.GetAffliction(afflictionPrefab.Identifier)?.Strength ?? 0.0f;
            float amount = Math.Min(StrengthPerSecond * deltaTime, MaxStrength - current);
            if (amount <= 0.0f) { return; }
            person.CharacterHealth.ApplyAffliction(person.AnimController.MainLimb, afflictionPrefab.Instantiate(amount, source: null));
        }
    }
}
