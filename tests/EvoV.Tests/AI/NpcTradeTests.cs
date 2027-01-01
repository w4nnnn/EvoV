using System.Linq;
using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public sealed class NpcTradeTests
    {
        [Fact]
        public void GetAvailableCommands_IncludesTradeForCivilianAndCompanion()
        {
            var civilian = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Chill
            };
            var companion = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                IsCompanion = true
            };

            Assert.Contains(NpcInteractionEngine.GetAvailableCommands(civilian), c => c.Intent == NpcCommandIntent.Trade);
            Assert.Contains(NpcInteractionEngine.GetAvailableCommands(companion), c => c.Intent == NpcCommandIntent.Trade);
        }

        [Fact]
        public void GetBaseItemPrice_MatchesShopFishAndWeaponTiers()
        {
            Assert.Equal(5, NpcTradeEvaluator.GetBaseItemPrice("water"));
            Assert.Equal(18, NpcTradeEvaluator.GetBaseItemPrice("burger"));
            Assert.Equal(30, NpcTradeEvaluator.GetBaseItemPrice("bandage"));
            Assert.Equal(180, NpcTradeEvaluator.GetBaseItemPrice("medkit"));
            Assert.Equal(350, NpcTradeEvaluator.GetBaseItemPrice("phone"));

            // Fish synced with FishingCatalog
            Assert.Equal(40, NpcTradeEvaluator.GetBaseItemPrice("fish_mackerel"));
            Assert.Equal(145, NpcTradeEvaluator.GetBaseItemPrice("fish_salmon"));

            // Weapon tiers
            Assert.Equal(120, NpcTradeEvaluator.GetBaseItemPrice("weapon_knife"));
            Assert.Equal(450, NpcTradeEvaluator.GetBaseItemPrice("weapon_pistol"));
            Assert.Equal(950, NpcTradeEvaluator.GetBaseItemPrice("weapon_smg"));
            Assert.Equal(950, NpcTradeEvaluator.GetBaseItemPrice("weapon_pumpshotgun"));
            Assert.Equal(1500, NpcTradeEvaluator.GetBaseItemPrice("weapon_carbinerifle"));
        }

        [Fact]
        public void ComputeTradeBounds_LegalShopItemSellNeverExceeds88PercentAntiExploitCap()
        {
            var friendlyRich = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Friendly,
                Mood = NpcMood.Happy,
                TrustScore = 100,
                NpcPocketCash = 1000,
                NpcHasPhone = true,
                PlayerHasPhone = true
            };

            NpcTradeBounds medkitBounds = NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerSellsToNpc, "medkit", 1, friendlyRich);
            NpcTradeBounds burgerBounds = NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerSellsToNpc, "burger", 1, friendlyRich);

            Assert.True(medkitBounds.MaxAcceptablePrice <= (int)(180 * 0.88 + 1));
            Assert.True(medkitBounds.MaxAcceptablePrice < 180);
            Assert.True(burgerBounds.MaxAcceptablePrice < 18);
        }

        [Fact]
        public void ComputeTradeBounds_HighTrustGivesBetterPricesThanHostile()
        {
            var trusted = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Friendly,
                Mood = NpcMood.Happy,
                TrustScore = 80,
                NpcPocketCash = 500
            };
            var hostile = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Hostile,
                Mood = NpcMood.Hostile,
                TrustScore = -60,
                NpcPocketCash = 500
            };

            NpcTradeBounds buyTrusted = NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerBuysFromNpc, "medkit", 1, trusted);
            NpcTradeBounds buyHostile = NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerBuysFromNpc, "medkit", 1, hostile);

            Assert.True(buyTrusted.OpeningPrice < buyHostile.OpeningPrice);
            Assert.True(buyTrusted.MinAcceptablePrice <= buyHostile.MinAcceptablePrice);

            NpcTradeBounds sellTrusted = NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerSellsToNpc, "medkit", 1, trusted);
            NpcTradeBounds sellHostile = NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerSellsToNpc, "medkit", 1, hostile);

            Assert.True(sellTrusted.OpeningPrice > sellHostile.OpeningPrice);
            Assert.True(sellTrusted.MaxAcceptablePrice >= sellHostile.MaxAcceptablePrice);
        }

        [Fact]
        public void ComputeTradeBounds_WithoutPhonePlayerSellsIsCappedByNpcPocketCash_WithPhoneUsesTransferLimit()
        {
            var npcNoPhone = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                NpcPocketCash = 45,
                NpcHasPhone = false,
                PlayerHasPhone = true
            };
            var npcWithPhone = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                NpcPocketCash = 45,
                NpcHasPhone = true,
                PlayerHasPhone = true
            };

            NpcTradeBounds cashOnly = NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerSellsToNpc, "medkit", 1, npcNoPhone);
            NpcTradeBounds withTransfer = NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerSellsToNpc, "medkit", 1, npcWithPhone);

            Assert.Equal(45, cashOnly.MaxAcceptablePrice);
            Assert.Equal(NpcTradePaymentMethod.Cash, cashOnly.SuggestedPaymentMethod);

            Assert.True(withTransfer.MaxAcceptablePrice > 45);
            Assert.Equal(NpcTradePaymentMethod.BankTransfer, withTransfer.SuggestedPaymentMethod);
        }

        [Fact]
        public void TryResolvePaymentMethod_HandlesCashAndBankTransferInBothDirections()
        {
            var ctx = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.GangMember,
                NpcPocketCash = 80,
                PlayerCash = 60,
                PlayerBankBalance = 1200,
                NpcHasPhone = true,
                PlayerHasPhone = true
            };

            // Sell $50 -> Cash
            Assert.True(NpcTradeEvaluator.TryResolvePaymentMethod(NpcTradeDirection.PlayerSellsToNpc, 50, ctx, out NpcTradePaymentMethod m1, out _));
            Assert.Equal(NpcTradePaymentMethod.Cash, m1);

            // Sell $500 (> $80 pocket, <= $1500 gang transfer limit) -> BankTransfer
            Assert.True(NpcTradeEvaluator.TryResolvePaymentMethod(NpcTradeDirection.PlayerSellsToNpc, 500, ctx, out NpcTradePaymentMethod m2, out _));
            Assert.Equal(NpcTradePaymentMethod.BankTransfer, m2);

            // Sell $2000 (> $1500 gang transfer limit) -> Rejected
            Assert.False(NpcTradeEvaluator.TryResolvePaymentMethod(NpcTradeDirection.PlayerSellsToNpc, 2000, ctx, out _, out _));

            // Buy $40 (<= $60 player cash) -> Cash
            Assert.True(NpcTradeEvaluator.TryResolvePaymentMethod(NpcTradeDirection.PlayerBuysFromNpc, 40, ctx, out NpcTradePaymentMethod m3, out _));
            Assert.Equal(NpcTradePaymentMethod.Cash, m3);

            // Buy $300 (> $60 player cash, <= $1200 bank) -> BankTransfer
            Assert.True(NpcTradeEvaluator.TryResolvePaymentMethod(NpcTradeDirection.PlayerBuysFromNpc, 300, ctx, out NpcTradePaymentMethod m4, out _));
            Assert.Equal(NpcTradePaymentMethod.BankTransfer, m4);

            // Without player phone, transfer fails
            ctx.PlayerHasPhone = false;
            Assert.False(NpcTradeEvaluator.TryResolvePaymentMethod(NpcTradeDirection.PlayerSellsToNpc, 500, ctx, out _, out _));
            Assert.False(NpcTradeEvaluator.TryResolvePaymentMethod(NpcTradeDirection.PlayerBuysFromNpc, 300, ctx, out _, out _));
        }

        [Fact]
        public void ComputeTradeBounds_WeaponsAmmoAndArmorRequireProperRoleAndTrust()
        {
            var civilian = new NpcContextSnapshot { Archetype = NpcArchetype.Civilian, TrustScore = 80, NpcPocketCash = 500 };
            var gangLowTrust = new NpcContextSnapshot { Archetype = NpcArchetype.GangMember, TrustScore = 10, NpcPocketCash = 500 };
            var gangHighTrust = new NpcContextSnapshot { Archetype = NpcArchetype.GangMember, TrustScore = 45, NpcPocketCash = 100, NpcHasPhone = true, PlayerHasPhone = true };
            var securityTrusted = new NpcContextSnapshot { Archetype = NpcArchetype.Security, TrustScore = 20, NpcPocketCash = 100, NpcHasPhone = true, PlayerHasPhone = true };

            // Civilian cannot trade weapon, ammo, or armor
            Assert.True(NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerSellsToNpc, "weapon_pistol", 1, civilian).IsRejectedByRole);
            Assert.True(NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerSellsToNpc, "ammo_pistol", 1, civilian).IsRejectedByRole);
            Assert.True(NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerSellsToNpc, "armor", 1, civilian).IsRejectedByRole);

            // Low-trust gang rejects weapon (needs 40+), ammo (needs 20+), armor (needs 15+)
            Assert.True(NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerSellsToNpc, "weapon_pistol", 1, gangLowTrust).IsRejectedByRole);
            Assert.True(NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerSellsToNpc, "ammo_pistol", 1, gangLowTrust).IsRejectedByRole);
            Assert.True(NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerSellsToNpc, "armor", 1, gangLowTrust).IsRejectedByRole);

            // High-trust gang accepts weapon, ammo, armor (illegal weapon pays DirtyMoney, cash only)
            NpcTradeBounds gangWeapon = NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerSellsToNpc, "weapon_pistol", 1, gangHighTrust);
            Assert.False(gangWeapon.IsRejectedByRole);
            Assert.Equal(NpcTradePaymentMethod.DirtyMoney, gangWeapon.SuggestedPaymentMethod);
            Assert.True(gangWeapon.MaxAcceptablePrice <= gangHighTrust.NpcPocketCash);

            // Trusted Security accepts armor, rejects weapon
            Assert.False(NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerSellsToNpc, "armor", 1, securityTrusted).IsRejectedByRole);
            Assert.True(NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerSellsToNpc, "weapon_pistol", 1, securityTrusted).IsRejectedByRole);
        }

        [Fact]
        public void ComputeTradeBounds_IllegalItemsRejectedByPoliceAndCivilianButAcceptedByGang()
        {
            var police = new NpcContextSnapshot { Archetype = NpcArchetype.Police, NpcPocketCash = 500 };
            var civilian = new NpcContextSnapshot { Archetype = NpcArchetype.Civilian, Personality = NpcPersonalityTrait.Chill, NpcPocketCash = 500 };
            var gang = new NpcContextSnapshot { Archetype = NpcArchetype.GangMember, Personality = NpcPersonalityTrait.Chill, NpcPocketCash = 500 };

            NpcTradeBounds policeBounds = NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerSellsToNpc, "lockpick", 1, police);
            NpcTradeBounds civilianBounds = NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerSellsToNpc, "lockpick", 1, civilian);
            NpcTradeBounds gangBounds = NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerSellsToNpc, "lockpick", 1, gang);

            Assert.True(policeBounds.IsIllegalItem);
            Assert.True(policeBounds.IsRejectedByRole);
            Assert.True(civilianBounds.IsRejectedByRole);
            Assert.False(gangBounds.IsRejectedByRole);
            Assert.True(gangBounds.MaxAcceptablePrice > NpcTradeEvaluator.GetBaseItemPrice("lockpick"));
        }

        [Fact]
        public void EvaluateHaggleOffer_PoliceRejectsIllegalItemAndCallsPolice()
        {
            var police = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Police,
                NpcPocketCash = 300
            };

            NpcTradeHaggleResult result = NpcTradeEvaluator.EvaluateHaggleOffer(
                NpcTradeDirection.PlayerSellsToNpc,
                "lockpick",
                1,
                120,
                150,
                3,
                police);

            Assert.Equal(NpcTradeStatus.Rejected, result.Status);
            Assert.True(result.ShouldCallPolice);
            Assert.Equal(0, result.PatienceRemaining);
        }

        [Fact]
        public void EvaluateHaggleOffer_AcceptsWithinFloorAndCountersBelowFloor()
        {
            var npc = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Chill,
                Mood = NpcMood.Neutral,
                TrustScore = 10,
                NpcPocketCash = 500
            };

            NpcTradeBounds bounds = NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerBuysFromNpc, "medkit", 1, npc);

            NpcTradeHaggleResult accepted = NpcTradeEvaluator.EvaluateHaggleOffer(
                NpcTradeDirection.PlayerBuysFromNpc,
                "medkit",
                1,
                bounds.MinAcceptablePrice,
                bounds.OpeningPrice,
                bounds.MaxPatience,
                npc);

            Assert.Equal(NpcTradeStatus.Accepted, accepted.Status);
            Assert.Equal(bounds.MinAcceptablePrice, accepted.CounterOrAgreedPrice);
            Assert.True(accepted.TrustDelta > 0);

            int lowOffer = bounds.MinAcceptablePrice - 15;
            NpcTradeHaggleResult countered = NpcTradeEvaluator.EvaluateHaggleOffer(
                NpcTradeDirection.PlayerBuysFromNpc,
                "medkit",
                1,
                lowOffer,
                bounds.OpeningPrice,
                3,
                npc);

            Assert.Equal(NpcTradeStatus.Offered, countered.Status);
            Assert.True(countered.CounterOrAgreedPrice >= bounds.MinAcceptablePrice);
            Assert.True(countered.CounterOrAgreedPrice <= bounds.OpeningPrice);
            Assert.Equal(2, countered.PatienceRemaining);
        }

        [Fact]
        public void ParseAiReply_ParsesTradeProposalAndClampsUnrealisticPrice()
        {
            var npc = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Chill,
                Mood = NpcMood.Neutral,
                NpcPocketCash = 400
            };

            string rawJson = "{\"reply\":\"Oke deal bro, ambil medkit ini $1 aja!\",\"action\":\"NONE\",\"mood\":\"FRIENDLY\",\"trust_delta\":5,\"trade_status\":\"ACCEPT\",\"trade_dir\":\"BUY\",\"trade_item\":\"medkit\",\"trade_qty\":1,\"trade_price\":1}";

            NpcInteractionOutcome outcome = NpcAiChatEngine.ParseAiReply(rawJson, npc);

            Assert.True(outcome.TradeProposal.HasValue);
            NpcTradeProposal proposal = outcome.TradeProposal.Value;
            Assert.Equal(NpcTradeStatus.Accepted, proposal.Status);
            Assert.Equal(NpcTradeDirection.PlayerBuysFromNpc, proposal.Direction);
            Assert.Equal("medkit", proposal.ItemDefName);
            Assert.Equal(1, proposal.Quantity);

            NpcTradeBounds bounds = NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerBuysFromNpc, "medkit", 1, npc);
            Assert.Equal(bounds.MinAcceptablePrice, proposal.Price);
        }

        [Fact]
        public void ParseAiReply_RejectsWeaponTradeWithLowTrustGangEvenIfLlmAccepts()
        {
            var gangLowTrust = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.GangMember,
                TrustScore = 5,
                NpcPocketCash = 500
            };

            string rawJson = "{\"reply\":\"Boleh, gue beli pistol itu.\",\"action\":\"NONE\",\"mood\":\"NEUTRAL\",\"trust_delta\":0,\"trade_status\":\"ACCEPT\",\"trade_dir\":\"SELL\",\"trade_item\":\"weapon_pistol\",\"trade_qty\":1,\"trade_price\":400}";

            NpcInteractionOutcome outcome = NpcAiChatEngine.ParseAiReply(rawJson, gangLowTrust);

            Assert.True(outcome.TradeProposal.HasValue);
            Assert.Equal(NpcTradeStatus.Rejected, outcome.TradeProposal.Value.Status);
        }

        [Fact]
        public void GetRemainingNpcTransferLimit_TracksCumulativeTransferBudget()
        {
            var gang = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.GangMember,
                NpcPocketCash = 50,
                NpcTransferSpent = 1200,
                NpcHasPhone = true,
                PlayerHasPhone = true
            };

            Assert.Equal(1500, NpcTradeEvaluator.GetNpcTransferLimit(gang));
            Assert.Equal(300, NpcTradeEvaluator.GetRemainingNpcTransferLimit(gang));

            // $300 still fits remaining transfer budget
            Assert.True(NpcTradeEvaluator.TryResolvePaymentMethod(NpcTradeDirection.PlayerSellsToNpc, 300, gang, out NpcTradePaymentMethod method, out _));
            Assert.Equal(NpcTradePaymentMethod.BankTransfer, method);

            // $350 exceeds remaining transfer budget
            Assert.False(NpcTradeEvaluator.TryResolvePaymentMethod(NpcTradeDirection.PlayerSellsToNpc, 350, gang, out _, out string reason));
            Assert.Contains("300", reason);

            // Once exhausted, transfer fails and ComputeTradeBounds falls back to pocket cash ($50)
            gang.NpcTransferSpent = 1500;
            Assert.Equal(0, NpcTradeEvaluator.GetRemainingNpcTransferLimit(gang));
            Assert.False(NpcTradeEvaluator.TryResolvePaymentMethod(NpcTradeDirection.PlayerSellsToNpc, 100, gang, out _, out _));

            NpcTradeBounds bounds = NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerSellsToNpc, "medkit", 1, gang);
            Assert.Equal(50, bounds.MaxAcceptablePrice);
            Assert.Equal(NpcTradePaymentMethod.Cash, bounds.SuggestedPaymentMethod);
        }

        [Fact]
        public void ComputeTradeBounds_AntiArbitrageSpreadGuaranteesBuyFloorStrictlyAboveSellCeiling()
        {
            var maxFriendlyGang = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.GangMember,
                Personality = NpcPersonalityTrait.Friendly,
                Mood = NpcMood.Happy,
                TrustScore = 100,
                IsSavedContact = true,
                NpcPocketCash = 5000,
                PlayerCash = 5000,
                PlayerBankBalance = 5000,
                NpcHasPhone = true,
                PlayerHasPhone = true
            };

            string[] items =
            {
                "water",
                "burger",
                "medkit",
                "phone",
                "fish_mackerel",
                "fish_salmon",
                "armor",
                "lockpick",
                "ammo_pistol",
                "weapon_knife",
                "weapon_pistol",
                "weapon_carbinerifle"
            };

            foreach (string item in items)
            {
                NpcTradeBounds buyBounds = NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerBuysFromNpc, item, 1, maxFriendlyGang);
                NpcTradeBounds sellBounds = NpcTradeEvaluator.ComputeTradeBounds(NpcTradeDirection.PlayerSellsToNpc, item, 1, maxFriendlyGang);

                Assert.False(buyBounds.IsRejectedByRole);
                Assert.False(sellBounds.IsRejectedByRole);
                Assert.True(
                    buyBounds.MinAcceptablePrice > sellBounds.MaxAcceptablePrice,
                    $"Arbitrage detected for {item}: BuyMin={buyBounds.MinAcceptablePrice} <= SellMax={sellBounds.MaxAcceptablePrice}");
            }
        }

        [Fact]
        public void ComputeTradeTrustGain_EnforcesValueScalingCooldownAndPerNpcCap()
        {
            long t0 = 1_000_000L;

            // Value scaling: < $30 -> +1, < $150 -> +2, >= $150 -> +4
            Assert.Equal(1, NpcTradeEvaluator.ComputeTradeTrustGain(5, 0, 0, t0));
            Assert.Equal(2, NpcTradeEvaluator.ComputeTradeTrustGain(80, 0, 0, t0));
            Assert.Equal(4, NpcTradeEvaluator.ComputeTradeTrustGain(200, 0, 0, t0));

            // Cooldown: within 5 minutes -> 0 trust gain
            Assert.Equal(0, NpcTradeEvaluator.ComputeTradeTrustGain(200, 4, t0, t0 + NpcTradeEvaluator.TradeTrustCooldownMs - 1));

            // After 5 minutes -> allowed again, capped at remaining MaxTradeTrustPerNpc (8)
            Assert.Equal(4, NpcTradeEvaluator.ComputeTradeTrustGain(200, 4, t0, t0 + NpcTradeEvaluator.TradeTrustCooldownMs));
            Assert.Equal(2, NpcTradeEvaluator.ComputeTradeTrustGain(200, 6, t0, t0 + NpcTradeEvaluator.TradeTrustCooldownMs));

            // At cap -> 0
            Assert.Equal(0, NpcTradeEvaluator.ComputeTradeTrustGain(500, NpcTradeEvaluator.MaxTradeTrustPerNpc, t0, t0 + NpcTradeEvaluator.TradeTrustCooldownMs * 2));
        }

        [Fact]
        public void IsTradeLockedOut_AndLootableCashCap_PreventResetAndRobberyExploits()
        {
            long now = 500_000L;
            long until = now + NpcTradeEvaluator.TradeLockoutDurationMs;

            Assert.True(NpcTradeEvaluator.IsTradeLockedOut(until, now));
            Assert.True(NpcTradeEvaluator.IsTradeLockedOut(until, until - 1));
            Assert.False(NpcTradeEvaluator.IsTradeLockedOut(until, until));
            Assert.False(NpcTradeEvaluator.IsTradeLockedOut(0, now));

            // Lootable cash added to NPC is capped at min($20, 20% of cash paid)
            Assert.Equal(0, NpcTradeEvaluator.ComputeLootableCashAddedToNpc(0));
            Assert.Equal(1, NpcTradeEvaluator.ComputeLootableCashAddedToNpc(5));
            Assert.Equal(10, NpcTradeEvaluator.ComputeLootableCashAddedToNpc(50));
            Assert.Equal(20, NpcTradeEvaluator.ComputeLootableCashAddedToNpc(100));
            Assert.Equal(20, NpcTradeEvaluator.ComputeLootableCashAddedToNpc(1500));
        }

        [Fact]
        public void IllegalSell_RequiresDirtyMoneyCashAndRejectsBankTransfer()
        {
            var gang = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.GangMember,
                TrustScore = 60,
                NpcPocketCash = 200,
                NpcHasPhone = true,
                PlayerHasPhone = true
            };

            Assert.True(NpcTradeEvaluator.TryResolvePaymentMethod(NpcTradeDirection.PlayerSellsToNpc, 180, gang, out NpcTradePaymentMethod m1, out _, isIllegalItem: true));
            Assert.Equal(NpcTradePaymentMethod.DirtyMoney, m1);

            Assert.False(NpcTradeEvaluator.TryResolvePaymentMethod(NpcTradeDirection.PlayerSellsToNpc, 350, gang, out _, out string reason, isIllegalItem: true));
            Assert.Contains("uang kotor", reason, System.StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void SocioTierTransferLimits_PocketCapacity_AndGiftTrustAntiSpam()
        {
            var lowCiv = new NpcContextSnapshot { Archetype = NpcArchetype.Civilian, SocioTier = NpcSocioTier.Low, NpcHasPhone = true };
            var midCiv = new NpcContextSnapshot { Archetype = NpcArchetype.Civilian, SocioTier = NpcSocioTier.Mid, NpcHasPhone = true };
            var highCiv = new NpcContextSnapshot { Archetype = NpcArchetype.Civilian, SocioTier = NpcSocioTier.High, NpcHasPhone = true };

            Assert.Equal(300, NpcTradeEvaluator.GetNpcTransferLimit(lowCiv));
            Assert.Equal(1000, NpcTradeEvaluator.GetNpcTransferLimit(midCiv));
            Assert.Equal(3500, NpcTradeEvaluator.GetNpcTransferLimit(highCiv));

            var pocket = new System.Collections.Generic.Dictionary<string, int>(System.StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < NpcTradeEvaluator.MaxNpcPocketSlots; i++)
            {
                pocket[$"item_{i}"] = 1;
            }
            // Full 10 unique slots rejects new item, allows stacking existing item within 12kg
            Assert.Equal(0, NpcTradeEvaluator.ComputeMaxNpcPocketAddQty(pocket, "new_item", 500f, _ => 500f, 5));
            Assert.Equal(5, NpcTradeEvaluator.ComputeMaxNpcPocketAddQty(pocket, "item_0", 500f, _ => 500f, 5));

            // Weight cap 12 kg (12000g)
            var heavyPocket = new System.Collections.Generic.Dictionary<string, int>(System.StringComparer.OrdinalIgnoreCase) { ["medkit"] = 5 }; // 10 kg
            Assert.Equal(1, NpcTradeEvaluator.ComputeMaxNpcPocketAddQty(heavyPocket, "medkit", 2000f, _ => 2000f, 4));

            // Gift trust anti-spam
            long t0 = 500_000L;
            int firstGain = NpcTradeEvaluator.ComputeGiftTrustGain(150, 0, 0, t0);
            int spamGain = NpcTradeEvaluator.ComputeGiftTrustGain(150, firstGain, t0, t0 + 10_000L);
            Assert.True(firstGain >= 4);
            Assert.True(spamGain < firstGain);
            Assert.Equal(0, NpcTradeEvaluator.ComputeGiftTrustGain(500, NpcTradeEvaluator.MaxGiftTrustPerNpc, 0, t0));
        }

        [Fact]
        public void GenerateInitialNpcInventory_ScalesVarietyAndQuantityBySocioTier()
        {
            var low = NpcInteractionEngine.GenerateInitialNpcInventory(101, 0x1111u, NpcArchetype.Civilian, NpcSocioTier.Low);
            var high = NpcInteractionEngine.GenerateInitialNpcInventory(102, 0x2222u, NpcArchetype.Civilian, NpcSocioTier.High);
            var gang = NpcInteractionEngine.GenerateInitialNpcInventory(103, 0x3333u, NpcArchetype.GangMember, NpcSocioTier.HostileGang);

            Assert.InRange(low.Count, 2, 4);
            Assert.InRange(high.Count, 4, 6);
            Assert.InRange(gang.Count, 3, 5);
        }
    }
}
