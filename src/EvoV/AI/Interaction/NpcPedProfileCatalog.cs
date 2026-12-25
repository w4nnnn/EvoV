using System;
using System.Collections.Generic;

namespace EvoV.AI
{
    public enum NpcPedSocialGroup
    {
        StreetUrban = 0,
        Elite = 1,
        Business = 2,
        BeachFitness = 3,
        HipsterCreative = 4,
        Tourist = 5,
        Nightlife = 6,
        WorkingClass = 7,
        EmergencyMedical = 8,
        LawEnforcement = 9,
        MilitarySecurity = 10,
        GangCriminal = 11,
        HomelessAddict = 12,
        CultSpiritual = 13
    }

    public enum NpcAgeBracket
    {
        Middle = 0,
        Young = 1,
        Older = 2
    }

    public readonly struct NpcPedModelProfile
    {
        public NpcPedModelProfile(
            uint modelHash,
            string modelName,
            NpcPedSocialGroup socialGroup,
            NpcAgeBracket ageBracket,
            string occupation,
            string fixedName = null)
        {
            ModelHash = modelHash;
            ModelName = modelName ?? string.Empty;
            SocialGroup = socialGroup;
            AgeBracket = ageBracket;
            Occupation = occupation ?? string.Empty;
            FixedName = fixedName ?? string.Empty;
        }

        public uint ModelHash { get; }
        public string ModelName { get; }
        public NpcPedSocialGroup SocialGroup { get; }
        public NpcAgeBracket AgeBracket { get; }
        public string Occupation { get; }
        public string FixedName { get; }
    }

    /// <summary>
    /// Model-hash catalog of GTA V human peds (based on MAFINS ped list)
    /// mapping each ped model to its realistic social group, age bracket, occupation,
    /// speaking style, quirks, and personality tendencies.
    /// </summary>
    public static class NpcPedProfileCatalog
    {
        private static readonly Dictionary<uint, NpcPedModelProfile> Profiles = BuildProfiles();

        public static int Count => Profiles.Count;

        public static bool TryGet(uint modelHash, out NpcPedModelProfile profile)
        {
            return Profiles.TryGetValue(modelHash, out profile);
        }

        public static NpcArchetype ResolveArchetypeFallback(uint modelHash, NpcArchetype currentArchetype)
        {
            if (currentArchetype != NpcArchetype.Civilian || !Profiles.TryGetValue(modelHash, out NpcPedModelProfile p))
            {
                return currentArchetype;
            }

            switch (p.SocialGroup)
            {
                case NpcPedSocialGroup.LawEnforcement:
                    return NpcArchetype.Police;
                case NpcPedSocialGroup.MilitarySecurity:
                    return NpcArchetype.Security;
                case NpcPedSocialGroup.GangCriminal:
                    return NpcArchetype.GangMember;
                case NpcPedSocialGroup.WorkingClass:
                case NpcPedSocialGroup.EmergencyMedical:
                    return NpcArchetype.Worker;
                default:
                    return currentArchetype;
            }
        }

        public static NpcPersonalityTrait ResolveWeightedPersonality(NpcPedSocialGroup group, int bucket0To99)
        {
            int b = Math.Abs(bucket0To99) % 100;
            switch (group)
            {
                case NpcPedSocialGroup.GangCriminal:
                    if (b < 55) return NpcPersonalityTrait.Hostile;
                    if (b < 82) return NpcPersonalityTrait.Chill;
                    if (b < 93) return NpcPersonalityTrait.Friendly;
                    return NpcPersonalityTrait.Nervous;
                case NpcPedSocialGroup.LawEnforcement:
                case NpcPedSocialGroup.MilitarySecurity:
                    if (b < 45) return NpcPersonalityTrait.Chill;
                    if (b < 80) return NpcPersonalityTrait.Hostile;
                    if (b < 95) return NpcPersonalityTrait.Friendly;
                    return NpcPersonalityTrait.Nervous;
                case NpcPedSocialGroup.Elite:
                    if (b < 38) return NpcPersonalityTrait.Hostile;
                    if (b < 68) return NpcPersonalityTrait.Chill;
                    if (b < 88) return NpcPersonalityTrait.Friendly;
                    return NpcPersonalityTrait.Nervous;
                case NpcPedSocialGroup.Business:
                    if (b < 40) return NpcPersonalityTrait.Chill;
                    if (b < 70) return NpcPersonalityTrait.Friendly;
                    if (b < 88) return NpcPersonalityTrait.Nervous;
                    return NpcPersonalityTrait.Hostile;
                case NpcPedSocialGroup.BeachFitness:
                case NpcPedSocialGroup.Tourist:
                case NpcPedSocialGroup.EmergencyMedical:
                    if (b < 55) return NpcPersonalityTrait.Friendly;
                    if (b < 88) return NpcPersonalityTrait.Chill;
                    if (b < 96) return NpcPersonalityTrait.Nervous;
                    return NpcPersonalityTrait.Hostile;
                case NpcPedSocialGroup.HipsterCreative:
                case NpcPedSocialGroup.Nightlife:
                    if (b < 42) return NpcPersonalityTrait.Friendly;
                    if (b < 76) return NpcPersonalityTrait.Chill;
                    if (b < 90) return NpcPersonalityTrait.Hostile;
                    return NpcPersonalityTrait.Nervous;
                case NpcPedSocialGroup.HomelessAddict:
                    if (b < 35) return NpcPersonalityTrait.Nervous;
                    if (b < 68) return NpcPersonalityTrait.Hostile;
                    if (b < 88) return NpcPersonalityTrait.Chill;
                    return NpcPersonalityTrait.Friendly;
                case NpcPedSocialGroup.CultSpiritual:
                    if (b < 45) return NpcPersonalityTrait.Chill;
                    if (b < 75) return NpcPersonalityTrait.Friendly;
                    if (b < 90) return NpcPersonalityTrait.Nervous;
                    return NpcPersonalityTrait.Hostile;
                case NpcPedSocialGroup.WorkingClass:
                    if (b < 45) return NpcPersonalityTrait.Chill;
                    if (b < 75) return NpcPersonalityTrait.Friendly;
                    if (b < 90) return NpcPersonalityTrait.Nervous;
                    return NpcPersonalityTrait.Hostile;
                default:
                    if (b < 36) return NpcPersonalityTrait.Friendly;
                    if (b < 68) return NpcPersonalityTrait.Chill;
                    if (b < 86) return NpcPersonalityTrait.Nervous;
                    return NpcPersonalityTrait.Hostile;
            }
        }

        public static string ResolveSpeakingStyle(NpcPedModelProfile profile, NpcPersonalityTrait personality)
        {
            string baseStyle;
            switch (profile.SocialGroup)
            {
                case NpcPedSocialGroup.Elite:
                    baseStyle = personality == NpcPersonalityTrait.Hostile ? "gaya elit, judes, dan merasa lebih tinggi" : "gaya elit, elegan, dan agak perfeksionis";
                    break;
                case NpcPedSocialGroup.Business:
                    baseStyle = "profesional, cepat, dan to the point";
                    break;
                case NpcPedSocialGroup.BeachFitness:
                    baseStyle = "santai, energik, dan ceria ala anak pantai";
                    break;
                case NpcPedSocialGroup.HipsterCreative:
                    baseStyle = "kasual, nyentrik, dan suka bahasa gaul indie";
                    break;
                case NpcPedSocialGroup.Tourist:
                    baseStyle = "ramah, penasaran, dan antusias seperti wisatawan";
                    break;
                case NpcPedSocialGroup.Nightlife:
                    baseStyle = personality == NpcPersonalityTrait.Hostile ? "blak-blakan, ketus, dan sudah hafal kerasnya malam" : "genit, santai, dan blak-blakan khas kehidupan malam";
                    break;
                case NpcPedSocialGroup.WorkingClass:
                    baseStyle = "apa adanya, ramah, tapi sedikit lelah habis kerja";
                    break;
                case NpcPedSocialGroup.EmergencyMedical:
                    baseStyle = "tenang, sigap, dan peduli ala tenaga darurat";
                    break;
                case NpcPedSocialGroup.LawEnforcement:
                    baseStyle = "tegas, formal, dan penuh wibawa ala aparat";
                    break;
                case NpcPedSocialGroup.MilitarySecurity:
                    baseStyle = "singkat, disiplin, dan selalu siaga";
                    break;
                case NpcPedSocialGroup.GangCriminal:
                    baseStyle = "slang jalanan keras, blak-blakan, dan waspada";
                    break;
                case NpcPedSocialGroup.HomelessAddict:
                    baseStyle = "serak, agak melantur, dan mudah curiga";
                    break;
                case NpcPedSocialGroup.CultSpiritual:
                    baseStyle = "misterius, puitis, dan suka menasihati soal hidup";
                    break;
                default:
                    baseStyle = personality == NpcPersonalityTrait.Hostile ? "ketus dan to the point" : "santai sehari-hari";
                    break;
            }

            if (profile.AgeBracket == NpcAgeBracket.Older)
            {
                return baseStyle + " (nada lebih tua dan berpengalaman)";
            }

            if (profile.AgeBracket == NpcAgeBracket.Young)
            {
                return baseStyle + " (gaya anak muda)";
            }

            return baseStyle;
        }

        public static string ResolveQuirk(NpcPedSocialGroup group, uint seed)
        {
            string[] pool;
            switch (group)
            {
                case NpcPedSocialGroup.Elite:
                    pool = new[] { "habis belanja barang mewah", "terobsesi tren dan reputasi", "sedang jaga image di tempat umum", "agak meremehkan orang yang terlihat biasa" };
                    break;
                case NpcPedSocialGroup.Business:
                    pool = new[] { "sedang mengejar jadwal rapat", "sibuk memikirkan target dan klien", "butuh kopi biar tetap fokus", "selalu menghitung untung-rugi" };
                    break;
                case NpcPedSocialGroup.BeachFitness:
                    pool = new[] { "baru selesai olahraga ringan", "hobi membahas pola hidup sehat", "sedang menikmati udara segar", "penuh semangat dan suka ngobrol santai" };
                    break;
                case NpcPedSocialGroup.HipsterCreative:
                    pool = new[] { "sedang mencari inspirasi kreatif", "suka mengomentari musik dan gaya orang", "hobi nongkrong di kafe lokal", "agak idealis soal seni dan budaya" };
                    break;
                case NpcPedSocialGroup.Tourist:
                    pool = new[] { "baru pertama kali keliling Los Santos", "suka foto-foto spot terkenal", "bingung arah jalan dan tempat makan enak", "kagum sekaligus waspada dengan suasana kota" };
                    break;
                case NpcPedSocialGroup.Nightlife:
                    pool = new[] { "baru selesai shift malam", "tahu banyak gosip klub dan orang berduit", "terbiasa menghadapi tamu aneh", "suka menakar isi dompet lawan bicara" };
                    break;
                case NpcPedSocialGroup.WorkingClass:
                    pool = new[] { "sedang istirahat di sela jam kerja", "lelah habis lembur seharian", "sering mengeluh soal biaya hidup", "suka ngobrol ringan melepas penat" };
                    break;
                case NpcPedSocialGroup.EmergencyMedical:
                    pool = new[] { "baru saja menangani panggilan darurat", "selalu memperhatikan kondisi fisik orang sekitar", "terbiasa tenang di situasi panik", "butuh istirahat sejenak setelah jaga" };
                    break;
                case NpcPedSocialGroup.LawEnforcement:
                    pool = new[] { "sedang memantau keamanan sekitar", "curiga pada gerak-gerik mencurigakan", "sangat patuh prosedur", "waspada terhadap potensi keributan" };
                    break;
                case NpcPedSocialGroup.MilitarySecurity:
                    pool = new[] { "selalu memindai ancaman di sekeliling", "tidak suka diganggu saat bertugas", "disiplin dan jarang berbasa-basi", "siap bereaksi cepat jika ada masalah" };
                    break;
                case NpcPedSocialGroup.GangCriminal:
                    pool = new[] { "sangat protektif terhadap wilayahnya", "curiga pada orang asing yang terlalu kepo", "selalu mencari peluang uang cepat", "gampang tersulut jika merasa diremehkan" };
                    break;
                case NpcPedSocialGroup.HomelessAddict:
                    pool = new[] { "sedang mencari recehan atau makanan", "sering mengoceh soal nasib hidup", "mudah gelisah bila didekati mendadak", "hafal sudut-sudut gelap jalanan" };
                    break;
                case NpcPedSocialGroup.CultSpiritual:
                    pool = new[] { "suka mengajak orang merenungi makna hidup", "yakin punya pencerahan khusus", "bicara dengan perumpamaan aneh", "mencari pengikut atau pendengar baru" };
                    break;
                default:
                    pool = new[] { "sedang santai cari angin", "suka gosip kejadian sekitar", "butuh teman ngobrol", "sedang terburu-buru" };
                    break;
            }

            return pool[seed % (uint)pool.Length];
        }

        private static Dictionary<uint, NpcPedModelProfile> BuildProfiles()
        {
            var map = new Dictionary<uint, NpcPedModelProfile>(819);
            map[225514697u] = new NpcPedModelProfile(225514697u, "player_zero", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Michael");
            map[2602752943u] = new NpcPedModelProfile(2602752943u, "player_one", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Franklin");
            map[2608926626u] = new NpcPedModelProfile(2608926626u, "player_two", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Trevor");
            map[2627665880u] = new NpcPedModelProfile(2627665880u, "mp_f_freemode_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[1885233650u] = new NpcPedModelProfile(1885233650u, "mp_m_freemode_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[808859815u] = new NpcPedModelProfile(808859815u, "a_f_m_beach_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Middle, "Pengunjung Pantai Vespucci");
            map[2359345766u] = new NpcPedModelProfile(2359345766u, "a_f_m_trampbeac_01", NpcPedSocialGroup.HomelessAddict, NpcAgeBracket.Middle, "Tunawisma");
            map[3349113128u] = new NpcPedModelProfile(3349113128u, "a_f_y_beach_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Pengunjung Pantai Vespucci");
            map[3188223741u] = new NpcPedModelProfile(3188223741u, "a_f_m_bevhills_01", NpcPedSocialGroup.Elite, NpcAgeBracket.Middle, "Sosialita Rockford Hills");
            map[2688103263u] = new NpcPedModelProfile(2688103263u, "a_f_m_bevhills_02", NpcPedSocialGroup.Elite, NpcAgeBracket.Middle, "Sosialita Rockford Hills");
            map[1146800212u] = new NpcPedModelProfile(1146800212u, "a_f_y_bevhills_01", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Sosialita Rockford Hills");
            map[1546450936u] = new NpcPedModelProfile(1546450936u, "a_f_y_bevhills_02", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Sosialita Rockford Hills");
            map[549978415u] = new NpcPedModelProfile(549978415u, "a_f_y_bevhills_03", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Sosialita Rockford Hills");
            map[920595805u] = new NpcPedModelProfile(920595805u, "a_f_y_bevhills_04", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Sosialita Rockford Hills");
            map[1004114196u] = new NpcPedModelProfile(1004114196u, "a_f_m_bodybuild_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Middle, "Binaragawan Pantai");
            map[532905404u] = new NpcPedModelProfile(532905404u, "a_f_m_business_02", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Eksekutif Bisnis");
            map[664399832u] = new NpcPedModelProfile(664399832u, "a_f_y_business_01", NpcPedSocialGroup.Business, NpcAgeBracket.Young, "Eksekutif Bisnis");
            map[826475330u] = new NpcPedModelProfile(826475330u, "a_f_y_business_02", NpcPedSocialGroup.Business, NpcAgeBracket.Young, "Eksekutif Bisnis");
            map[2928082356u] = new NpcPedModelProfile(2928082356u, "a_f_y_business_03", NpcPedSocialGroup.Business, NpcAgeBracket.Young, "Eksekutif Bisnis");
            map[3083210802u] = new NpcPedModelProfile(3083210802u, "a_f_y_business_04", NpcPedSocialGroup.Business, NpcAgeBracket.Young, "Eksekutif Bisnis");
            map[1699403886u] = new NpcPedModelProfile(1699403886u, "a_f_m_downtown_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Pusat Kota");
            map[3680420864u] = new NpcPedModelProfile(3680420864u, "a_f_y_scdressy_01", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Sosialita Rockford Hills");
            map[2638072698u] = new NpcPedModelProfile(2638072698u, "a_f_m_eastsa_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga East Los Santos");
            map[1674107025u] = new NpcPedModelProfile(1674107025u, "a_f_m_eastsa_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga East Los Santos");
            map[4121954205u] = new NpcPedModelProfile(4121954205u, "a_f_y_eastsa_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga East Los Santos");
            map[70821038u] = new NpcPedModelProfile(70821038u, "a_f_y_eastsa_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga East Los Santos");
            map[1371553700u] = new NpcPedModelProfile(1371553700u, "a_f_y_eastsa_03", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga East Los Santos");
            map[1755064960u] = new NpcPedModelProfile(1755064960u, "a_f_y_epsilon_01", NpcPedSocialGroup.CultSpiritual, NpcAgeBracket.Young, "Pengikut Sekte Epsilon");
            map[4206136267u] = new NpcPedModelProfile(4206136267u, "a_f_m_fatbla_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[3050275044u] = new NpcPedModelProfile(3050275044u, "a_f_m_fatcult_01", NpcPedSocialGroup.CultSpiritual, NpcAgeBracket.Middle, "Anggota Sekte Altruist");
            map[951767867u] = new NpcPedModelProfile(951767867u, "a_f_m_fatwhite_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[1348537411u] = new NpcPedModelProfile(1348537411u, "a_f_y_femaleagent", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[1165780219u] = new NpcPedModelProfile(1165780219u, "a_f_y_fitness_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Penggiat Fitness");
            map[331645324u] = new NpcPedModelProfile(331645324u, "a_f_y_fitness_02", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Penggiat Fitness");
            map[793439294u] = new NpcPedModelProfile(793439294u, "a_f_y_genhot_01", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Sosialita Rockford Hills");
            map[1640504453u] = new NpcPedModelProfile(1640504453u, "a_f_o_genstreet_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Older, "Warga Los Santos");
            map[2434503858u] = new NpcPedModelProfile(2434503858u, "a_f_y_gencaspat_01", NpcPedSocialGroup.Tourist, NpcAgeBracket.Young, "Pengunjung Kasino");
            map[279228114u] = new NpcPedModelProfile(279228114u, "a_f_y_smartcaspat_01", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Tamu VIP Kasino");
            map[2111372120u] = new NpcPedModelProfile(2111372120u, "a_f_y_golfer_01", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Pegolf Elit");
            map[813893651u] = new NpcPedModelProfile(813893651u, "a_f_y_hiker_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Pendaki Gunung");
            map[343259175u] = new NpcPedModelProfile(343259175u, "a_f_y_hippie_01", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Young, "Komunitas Hippie");
            map[2185745201u] = new NpcPedModelProfile(2185745201u, "a_f_y_hipster_01", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Young, "Anak Indie / Hipster");
            map[2549481101u] = new NpcPedModelProfile(2549481101u, "a_f_y_hipster_02", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Young, "Anak Indie / Hipster");
            map[2780469782u] = new NpcPedModelProfile(2780469782u, "a_f_y_hipster_03", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Young, "Anak Indie / Hipster");
            map[429425116u] = new NpcPedModelProfile(429425116u, "a_f_y_hipster_04", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Young, "Anak Indie / Hipster");
            map[3134700416u] = new NpcPedModelProfile(3134700416u, "a_f_o_indian_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Older, "Warga Los Santos");
            map[153984193u] = new NpcPedModelProfile(153984193u, "a_f_y_indian_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[3343476521u] = new NpcPedModelProfile(3343476521u, "a_f_y_runner_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Pelari / Jogger");
            map[3675473203u] = new NpcPedModelProfile(3675473203u, "a_f_y_juggalo_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Anak Komunitas Jalanan");
            map[1388848350u] = new NpcPedModelProfile(1388848350u, "a_f_m_ktown_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Koreatown");
            map[1090617681u] = new NpcPedModelProfile(1090617681u, "a_f_m_ktown_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Koreatown");
            map[1204772502u] = new NpcPedModelProfile(1204772502u, "a_f_o_ktown_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Older, "Warga Koreatown");
            map[379310561u] = new NpcPedModelProfile(379310561u, "a_f_m_prolhost_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[1064866854u] = new NpcPedModelProfile(1064866854u, "a_f_y_rurmeth_01", NpcPedSocialGroup.HomelessAddict, NpcAgeBracket.Young, "Pecandu Jalanan");
            map[3725461865u] = new NpcPedModelProfile(3725461865u, "a_f_m_salton_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Pinggiran Blaine County");
            map[3439295882u] = new NpcPedModelProfile(3439295882u, "a_f_o_salton_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Older, "Warga Pinggiran Blaine County");
            map[1767892582u] = new NpcPedModelProfile(1767892582u, "a_f_y_skater_01", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Young, "Skater Jalanan");
            map[2962707003u] = new NpcPedModelProfile(2962707003u, "a_f_m_skidrow_01", NpcPedSocialGroup.HomelessAddict, NpcAgeBracket.Middle, "Tunawisma");
            map[1951946145u] = new NpcPedModelProfile(1951946145u, "a_f_m_soucent_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga South Los Santos");
            map[4079145784u] = new NpcPedModelProfile(4079145784u, "a_f_m_soucent_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga South Los Santos");
            map[3454621138u] = new NpcPedModelProfile(3454621138u, "a_f_m_soucentmc_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga South Los Santos");
            map[1039800368u] = new NpcPedModelProfile(1039800368u, "a_f_o_soucent_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Older, "Warga South Los Santos");
            map[2775443222u] = new NpcPedModelProfile(2775443222u, "a_f_o_soucent_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Older, "Warga South Los Santos");
            map[744758650u] = new NpcPedModelProfile(744758650u, "a_f_y_soucent_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga South Los Santos");
            map[1519319503u] = new NpcPedModelProfile(1519319503u, "a_f_y_soucent_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga South Los Santos");
            map[2276611093u] = new NpcPedModelProfile(2276611093u, "a_f_y_soucent_03", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga South Los Santos");
            map[1426880966u] = new NpcPedModelProfile(1426880966u, "a_f_y_tennis_01", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Petenis Klub Elit");
            map[2633130371u] = new NpcPedModelProfile(2633130371u, "a_f_y_topless_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Pengunjung Pantai Vespucci");
            map[1347814329u] = new NpcPedModelProfile(1347814329u, "a_f_m_tourist_01", NpcPedSocialGroup.Tourist, NpcAgeBracket.Middle, "Turis Wisata");
            map[1446741360u] = new NpcPedModelProfile(1446741360u, "a_f_y_tourist_01", NpcPedSocialGroup.Tourist, NpcAgeBracket.Young, "Turis Wisata");
            map[2435054400u] = new NpcPedModelProfile(2435054400u, "a_f_y_tourist_02", NpcPedSocialGroup.Tourist, NpcAgeBracket.Young, "Turis Wisata");
            map[1224306523u] = new NpcPedModelProfile(1224306523u, "a_f_m_tramp_01", NpcPedSocialGroup.HomelessAddict, NpcAgeBracket.Middle, "Tunawisma");
            map[435429221u] = new NpcPedModelProfile(435429221u, "a_f_y_vinewood_01", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Sosialita Vinewood");
            map[3669401835u] = new NpcPedModelProfile(3669401835u, "a_f_y_vinewood_02", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Sosialita Vinewood");
            map[933092024u] = new NpcPedModelProfile(933092024u, "a_f_y_vinewood_03", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Sosialita Vinewood");
            map[4209271110u] = new NpcPedModelProfile(4209271110u, "a_f_y_vinewood_04", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Sosialita Vinewood");
            map[3290105390u] = new NpcPedModelProfile(3290105390u, "a_f_y_yoga_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Instruktur / Penggiat Yoga");
            map[1744231373u] = new NpcPedModelProfile(1744231373u, "a_f_y_clubcust_01", NpcPedSocialGroup.Tourist, NpcAgeBracket.Young, "Pengunjung Klub Malam");
            map[357447289u] = new NpcPedModelProfile(357447289u, "a_f_y_clubcust_02", NpcPedSocialGroup.Tourist, NpcAgeBracket.Young, "Pengunjung Klub Malam");
            map[10751269u] = new NpcPedModelProfile(10751269u, "a_f_y_clubcust_03", NpcPedSocialGroup.Tourist, NpcAgeBracket.Young, "Pengunjung Klub Malam");
            map[2464671085u] = new NpcPedModelProfile(2464671085u, "a_f_y_bevhills_05", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Sosialita Rockford Hills");
            map[3513928062u] = new NpcPedModelProfile(3513928062u, "a_m_m_afriamer_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[1413662315u] = new NpcPedModelProfile(1413662315u, "a_m_m_acult_01", NpcPedSocialGroup.CultSpiritual, NpcAgeBracket.Middle, "Anggota Sekte Altruist");
            map[1430544400u] = new NpcPedModelProfile(1430544400u, "a_m_o_acult_01", NpcPedSocialGroup.CultSpiritual, NpcAgeBracket.Older, "Anggota Sekte Altruist");
            map[1268862154u] = new NpcPedModelProfile(1268862154u, "a_m_o_acult_02", NpcPedSocialGroup.CultSpiritual, NpcAgeBracket.Older, "Anggota Sekte Altruist");
            map[3043264555u] = new NpcPedModelProfile(3043264555u, "a_m_y_acult_01", NpcPedSocialGroup.CultSpiritual, NpcAgeBracket.Young, "Anggota Sekte Altruist");
            map[2162532142u] = new NpcPedModelProfile(2162532142u, "a_m_y_acult_02", NpcPedSocialGroup.CultSpiritual, NpcAgeBracket.Young, "Anggota Sekte Altruist");
            map[1077785853u] = new NpcPedModelProfile(1077785853u, "a_m_m_beach_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Middle, "Pengunjung Pantai Vespucci");
            map[2021631368u] = new NpcPedModelProfile(2021631368u, "a_m_m_beach_02", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Middle, "Pengunjung Pantai Vespucci");
            map[1264920838u] = new NpcPedModelProfile(1264920838u, "a_m_y_musclbeac_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Binaragawan Pantai");
            map[3374523516u] = new NpcPedModelProfile(3374523516u, "a_m_y_musclbeac_02", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Binaragawan Pantai");
            map[1561088805u] = new NpcPedModelProfile(1561088805u, "a_m_m_mlcrisis_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Biker Santai");
            map[2600762591u] = new NpcPedModelProfile(2600762591u, "a_m_y_gencaspat_01", NpcPedSocialGroup.Tourist, NpcAgeBracket.Young, "Pengunjung Kasino");
            map[553826858u] = new NpcPedModelProfile(553826858u, "a_m_y_smartcaspat_01", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Tamu VIP Kasino");
            map[2217202584u] = new NpcPedModelProfile(2217202584u, "a_m_o_beach_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Older, "Pengunjung Pantai Vespucci");
            map[1404403376u] = new NpcPedModelProfile(1404403376u, "a_m_m_trampbeac_01", NpcPedSocialGroup.HomelessAddict, NpcAgeBracket.Middle, "Tunawisma");
            map[3523131524u] = new NpcPedModelProfile(3523131524u, "a_m_y_beach_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Pengunjung Pantai Vespucci");
            map[600300561u] = new NpcPedModelProfile(600300561u, "a_m_y_beach_02", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Pengunjung Pantai Vespucci");
            map[3886638041u] = new NpcPedModelProfile(3886638041u, "a_m_y_beach_03", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Pengunjung Pantai Vespucci");
            map[1423699487u] = new NpcPedModelProfile(1423699487u, "a_m_m_bevhills_01", NpcPedSocialGroup.Elite, NpcAgeBracket.Middle, "Sosialita Rockford Hills");
            map[1068876755u] = new NpcPedModelProfile(1068876755u, "a_m_m_bevhills_02", NpcPedSocialGroup.Elite, NpcAgeBracket.Middle, "Sosialita Rockford Hills");
            map[1982350912u] = new NpcPedModelProfile(1982350912u, "a_m_y_bevhills_01", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Sosialita Rockford Hills");
            map[1720428295u] = new NpcPedModelProfile(1720428295u, "a_m_y_bevhills_02", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Sosialita Rockford Hills");
            map[3482496489u] = new NpcPedModelProfile(3482496489u, "a_m_y_stbla_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[2563194959u] = new NpcPedModelProfile(2563194959u, "a_m_y_stbla_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[933205398u] = new NpcPedModelProfile(933205398u, "a_m_y_breakdance_01", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Young, "Penari Breakdance");
            map[2597531625u] = new NpcPedModelProfile(2597531625u, "a_m_y_busicas_01", NpcPedSocialGroup.Business, NpcAgeBracket.Young, "Eksekutif Bisnis");
            map[2120901815u] = new NpcPedModelProfile(2120901815u, "a_m_m_business_01", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Eksekutif Bisnis");
            map[3382649284u] = new NpcPedModelProfile(3382649284u, "a_m_y_business_01", NpcPedSocialGroup.Business, NpcAgeBracket.Young, "Eksekutif Bisnis");
            map[3014915558u] = new NpcPedModelProfile(3014915558u, "a_m_y_business_02", NpcPedSocialGroup.Business, NpcAgeBracket.Young, "Eksekutif Bisnis");
            map[2705543429u] = new NpcPedModelProfile(2705543429u, "a_m_y_business_03", NpcPedSocialGroup.Business, NpcAgeBracket.Young, "Eksekutif Bisnis");
            map[4257633223u] = new NpcPedModelProfile(4257633223u, "a_m_y_cyclist_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Pesepeda");
            map[4282288299u] = new NpcPedModelProfile(4282288299u, "a_m_y_dhill_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Pesepeda");
            map[766375082u] = new NpcPedModelProfile(766375082u, "a_m_y_downtown_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Pusat Kota");
            map[4188468543u] = new NpcPedModelProfile(4188468543u, "a_m_m_eastsa_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga East Los Santos");
            map[131961260u] = new NpcPedModelProfile(131961260u, "a_m_m_eastsa_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga East Los Santos");
            map[2756120947u] = new NpcPedModelProfile(2756120947u, "a_m_y_eastsa_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga East Los Santos");
            map[377976310u] = new NpcPedModelProfile(377976310u, "a_m_y_eastsa_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga East Los Santos");
            map[2010389054u] = new NpcPedModelProfile(2010389054u, "a_m_y_epsilon_01", NpcPedSocialGroup.CultSpiritual, NpcAgeBracket.Young, "Pengikut Sekte Epsilon");
            map[2860711835u] = new NpcPedModelProfile(2860711835u, "a_m_y_epsilon_02", NpcPedSocialGroup.CultSpiritual, NpcAgeBracket.Young, "Pengikut Sekte Epsilon");
            map[2488675799u] = new NpcPedModelProfile(2488675799u, "a_m_m_farmer_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Petani / Tukang Taman");
            map[1641152947u] = new NpcPedModelProfile(1641152947u, "a_m_m_fatlatin_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[3519864886u] = new NpcPedModelProfile(3519864886u, "a_m_y_gay_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[2775713665u] = new NpcPedModelProfile(2775713665u, "a_m_y_gay_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[115168927u] = new NpcPedModelProfile(115168927u, "a_m_m_genfat_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[330231874u] = new NpcPedModelProfile(330231874u, "a_m_m_genfat_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[2908022696u] = new NpcPedModelProfile(2908022696u, "a_m_o_genstreet_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Older, "Warga Los Santos");
            map[2557996913u] = new NpcPedModelProfile(2557996913u, "a_m_y_genstreet_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[891398354u] = new NpcPedModelProfile(891398354u, "a_m_y_genstreet_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[2850754114u] = new NpcPedModelProfile(2850754114u, "a_m_m_golfer_01", NpcPedSocialGroup.Elite, NpcAgeBracket.Middle, "Pegolf Elit");
            map[3609190705u] = new NpcPedModelProfile(3609190705u, "a_m_y_golfer_01", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Pegolf Elit");
            map[1809430156u] = new NpcPedModelProfile(1809430156u, "a_m_m_hasjew_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[3782053633u] = new NpcPedModelProfile(3782053633u, "a_m_y_hasjew_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[1358380044u] = new NpcPedModelProfile(1358380044u, "a_m_y_hiker_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Pendaki Gunung");
            map[1822107721u] = new NpcPedModelProfile(1822107721u, "a_m_m_hillbilly_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Pinggiran Blaine County");
            map[2064532783u] = new NpcPedModelProfile(2064532783u, "a_m_m_hillbilly_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Pinggiran Blaine County");
            map[2097407511u] = new NpcPedModelProfile(2097407511u, "a_m_y_hippy_01", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Young, "Komunitas Hippie");
            map[587703123u] = new NpcPedModelProfile(587703123u, "a_m_y_hipster_01", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Young, "Anak Indie / Hipster");
            map[349505262u] = new NpcPedModelProfile(349505262u, "a_m_y_hipster_02", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Young, "Anak Indie / Hipster");
            map[1312913862u] = new NpcPedModelProfile(1312913862u, "a_m_y_hipster_03", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Young, "Anak Indie / Hipster");
            map[3721046572u] = new NpcPedModelProfile(3721046572u, "a_m_m_indian_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[706935758u] = new NpcPedModelProfile(706935758u, "a_m_y_indian_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[767028979u] = new NpcPedModelProfile(767028979u, "a_m_y_jetski_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Pemain Jetski");
            map[623927022u] = new NpcPedModelProfile(623927022u, "a_m_y_runner_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Pelari / Jogger");
            map[2218630415u] = new NpcPedModelProfile(2218630415u, "a_m_y_runner_02", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Pelari / Jogger");
            map[2445950508u] = new NpcPedModelProfile(2445950508u, "a_m_y_juggalo_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Anak Komunitas Jalanan");
            map[3512565361u] = new NpcPedModelProfile(3512565361u, "a_m_m_ktown_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Koreatown");
            map[355916122u] = new NpcPedModelProfile(355916122u, "a_m_o_ktown_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Older, "Warga Koreatown");
            map[452351020u] = new NpcPedModelProfile(452351020u, "a_m_y_ktown_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Koreatown");
            map[696250687u] = new NpcPedModelProfile(696250687u, "a_m_y_ktown_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Koreatown");
            map[3265820418u] = new NpcPedModelProfile(3265820418u, "a_m_m_stlat_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[2255803900u] = new NpcPedModelProfile(2255803900u, "a_m_y_stlat_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[321657486u] = new NpcPedModelProfile(321657486u, "a_m_y_latino_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[803106487u] = new NpcPedModelProfile(803106487u, "a_m_m_malibu_01", NpcPedSocialGroup.Elite, NpcAgeBracket.Middle, "Sosialita Rockford Hills");
            map[1768677545u] = new NpcPedModelProfile(1768677545u, "a_m_y_methhead_01", NpcPedSocialGroup.HomelessAddict, NpcAgeBracket.Young, "Pecandu Jalanan");
            map[2992445106u] = new NpcPedModelProfile(2992445106u, "a_m_m_mexlabor_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Pekerja Harian");
            map[3716251309u] = new NpcPedModelProfile(3716251309u, "a_m_m_mexcntry_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Pinggiran Blaine County");
            map[810804565u] = new NpcPedModelProfile(810804565u, "a_m_y_mexthug_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Jalanan");
            map[1694362237u] = new NpcPedModelProfile(1694362237u, "a_m_y_motox_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Pembalap Motor");
            map[2007797722u] = new NpcPedModelProfile(2007797722u, "a_m_y_motox_02", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Pembalap Motor");
            map[1746653202u] = new NpcPedModelProfile(1746653202u, "a_m_m_og_boss_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Jalanan");
            map[3972697109u] = new NpcPedModelProfile(3972697109u, "a_m_m_paparazzi_01", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "Paparazzi");
            map[2849617566u] = new NpcPedModelProfile(2849617566u, "a_m_m_polynesian_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[2206530719u] = new NpcPedModelProfile(2206530719u, "a_m_y_polynesian_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[2534589327u] = new NpcPedModelProfile(2534589327u, "a_m_m_prolhost_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[4116817094u] = new NpcPedModelProfile(4116817094u, "a_m_y_roadcyc_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Pesepeda");
            map[1001210244u] = new NpcPedModelProfile(1001210244u, "a_m_m_rurmeth_01", NpcPedSocialGroup.HomelessAddict, NpcAgeBracket.Middle, "Pecandu Jalanan");
            map[1328415626u] = new NpcPedModelProfile(1328415626u, "a_m_m_salton_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Pinggiran Blaine County");
            map[1626646295u] = new NpcPedModelProfile(1626646295u, "a_m_m_salton_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Pinggiran Blaine County");
            map[2995538501u] = new NpcPedModelProfile(2995538501u, "a_m_m_salton_03", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Pinggiran Blaine County");
            map[2521108919u] = new NpcPedModelProfile(2521108919u, "a_m_m_salton_04", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Pinggiran Blaine County");
            map[539004493u] = new NpcPedModelProfile(539004493u, "a_m_o_salton_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Older, "Warga Pinggiran Blaine County");
            map[3613420592u] = new NpcPedModelProfile(3613420592u, "a_m_y_salton_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Pinggiran Blaine County");
            map[3654768780u] = new NpcPedModelProfile(3654768780u, "a_m_m_skater_01", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "Skater Jalanan");
            map[3250873975u] = new NpcPedModelProfile(3250873975u, "a_m_y_skater_01", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Young, "Skater Jalanan");
            map[2952446692u] = new NpcPedModelProfile(2952446692u, "a_m_y_skater_02", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Young, "Skater Jalanan");
            map[32417469u] = new NpcPedModelProfile(32417469u, "a_m_m_skidrow_01", NpcPedSocialGroup.HomelessAddict, NpcAgeBracket.Middle, "Tunawisma");
            map[193817059u] = new NpcPedModelProfile(193817059u, "a_m_m_socenlat_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga South Los Santos");
            map[1750583735u] = new NpcPedModelProfile(1750583735u, "a_m_m_soucent_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga South Los Santos");
            map[2674735073u] = new NpcPedModelProfile(2674735073u, "a_m_m_soucent_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga South Los Santos");
            map[2346291386u] = new NpcPedModelProfile(2346291386u, "a_m_m_soucent_03", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga South Los Santos");
            map[3271294718u] = new NpcPedModelProfile(3271294718u, "a_m_m_soucent_04", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga South Los Santos");
            map[718836251u] = new NpcPedModelProfile(718836251u, "a_m_o_soucent_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Older, "Warga South Los Santos");
            map[1082572151u] = new NpcPedModelProfile(1082572151u, "a_m_o_soucent_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Older, "Warga South Los Santos");
            map[238213328u] = new NpcPedModelProfile(238213328u, "a_m_o_soucent_03", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Older, "Warga South Los Santos");
            map[3877027275u] = new NpcPedModelProfile(3877027275u, "a_m_y_soucent_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga South Los Santos");
            map[2896414922u] = new NpcPedModelProfile(2896414922u, "a_m_y_soucent_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga South Los Santos");
            map[3287349092u] = new NpcPedModelProfile(3287349092u, "a_m_y_soucent_03", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga South Los Santos");
            map[2318861297u] = new NpcPedModelProfile(2318861297u, "a_m_y_soucent_04", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga South Los Santos");
            map[3072929548u] = new NpcPedModelProfile(3072929548u, "a_m_y_sunbathe_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Pengunjung Pantai Vespucci");
            map[3938633710u] = new NpcPedModelProfile(3938633710u, "a_m_y_surfer_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Peselancar Pantai");
            map[1416254276u] = new NpcPedModelProfile(1416254276u, "a_m_m_tennis_01", NpcPedSocialGroup.Elite, NpcAgeBracket.Middle, "Petenis Klub Elit");
            map[3365863812u] = new NpcPedModelProfile(3365863812u, "a_m_m_tourist_01", NpcPedSocialGroup.Tourist, NpcAgeBracket.Middle, "Turis Wisata");
            map[516505552u] = new NpcPedModelProfile(516505552u, "a_m_m_tramp_01", NpcPedSocialGroup.HomelessAddict, NpcAgeBracket.Middle, "Tunawisma");
            map[390939205u] = new NpcPedModelProfile(390939205u, "a_m_o_tramp_01", NpcPedSocialGroup.HomelessAddict, NpcAgeBracket.Older, "Tunawisma");
            map[3773208948u] = new NpcPedModelProfile(3773208948u, "a_m_m_tranvest_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[4144940484u] = new NpcPedModelProfile(4144940484u, "a_m_m_tranvest_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[2114544056u] = new NpcPedModelProfile(2114544056u, "a_m_y_beachvesp_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Pengunjung Pantai Vespucci");
            map[3394697810u] = new NpcPedModelProfile(3394697810u, "a_m_y_beachvesp_02", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Pengunjung Pantai Vespucci");
            map[3247667175u] = new NpcPedModelProfile(3247667175u, "a_m_y_vindouche_01", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Sosialita Vinewood");
            map[1264851357u] = new NpcPedModelProfile(1264851357u, "a_m_y_vinewood_01", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Sosialita Vinewood");
            map[1561705728u] = new NpcPedModelProfile(1561705728u, "a_m_y_vinewood_02", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Sosialita Vinewood");
            map[534725268u] = new NpcPedModelProfile(534725268u, "a_m_y_vinewood_03", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Sosialita Vinewood");
            map[835315305u] = new NpcPedModelProfile(835315305u, "a_m_y_vinewood_04", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Sosialita Vinewood");
            map[605602864u] = new NpcPedModelProfile(605602864u, "a_m_y_stwhi_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[919005580u] = new NpcPedModelProfile(919005580u, "a_m_y_stwhi_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[2869588309u] = new NpcPedModelProfile(2869588309u, "a_m_y_yoga_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Instruktur / Penggiat Yoga");
            map[2813792322u] = new NpcPedModelProfile(2813792322u, "a_m_y_clubcust_01", NpcPedSocialGroup.Tourist, NpcAgeBracket.Young, "Pengunjung Klub Malam");
            map[3324988722u] = new NpcPedModelProfile(3324988722u, "a_m_y_clubcust_02", NpcPedSocialGroup.Tourist, NpcAgeBracket.Young, "Pengunjung Klub Malam");
            map[3572886207u] = new NpcPedModelProfile(3572886207u, "a_m_y_clubcust_03", NpcPedSocialGroup.Tourist, NpcAgeBracket.Young, "Pengunjung Klub Malam");
            map[2306246977u] = new NpcPedModelProfile(2306246977u, "csb_abigail", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Abigail Mathers");
            map[3614493108u] = new NpcPedModelProfile(3614493108u, "csb_agent", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Agen Federal");
            map[756308504u] = new NpcPedModelProfile(756308504u, "csb_agatha", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Eksekutif Bisnis", "Agatha Baker");
            map[1427949869u] = new NpcPedModelProfile(1427949869u, "csb_avery", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Eksekutif Bisnis", "Avery Duggan");
            map[1841036427u] = new NpcPedModelProfile(1841036427u, "csb_mp_agent14", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Agen Federal");
            map[2515474659u] = new NpcPedModelProfile(2515474659u, "cs_amandatownley", NpcPedSocialGroup.Elite, NpcAgeBracket.Middle, "Sosialita Rockford Hills", "Amanda De Santa");
            map[3881194279u] = new NpcPedModelProfile(3881194279u, "cs_andreas", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Andreas Sanchez");
            map[117698822u] = new NpcPedModelProfile(117698822u, "csb_anita", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Anita Mendoza");
            map[2781317046u] = new NpcPedModelProfile(2781317046u, "csb_anton", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Anton Beaudelaire");
            map[650367097u] = new NpcPedModelProfile(650367097u, "cs_ashley", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Ashley Butler");
            map[406009421u] = new NpcPedModelProfile(406009421u, "csb_avon", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Avon Hertz");
            map[2884567044u] = new NpcPedModelProfile(2884567044u, "csb_ballasog", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Ballas");
            map[2539657518u] = new NpcPedModelProfile(2539657518u, "cs_bankman", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Manajer Bank");
            map[1767447799u] = new NpcPedModelProfile(1767447799u, "cs_barry", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Barry");
            map[3027157846u] = new NpcPedModelProfile(3027157846u, "cs_beverly", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Beverly Felton");
            map[3361779221u] = new NpcPedModelProfile(3361779221u, "csb_brucie2", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Brucie Kibbutz");
            map[2905870170u] = new NpcPedModelProfile(2905870170u, "cs_orleans", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Bigfoot");
            map[1594283837u] = new NpcPedModelProfile(1594283837u, "csb_bogdan", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Bogdan");
            map[4024807398u] = new NpcPedModelProfile(4024807398u, "cs_brad", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Brad");
            map[1915268960u] = new NpcPedModelProfile(1915268960u, "cs_bradcadaver", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Brad's Cadaver");
            map[2193587873u] = new NpcPedModelProfile(2193587873u, "csb_bride", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[2363277399u] = new NpcPedModelProfile(2363277399u, "csb_burgerdrug", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Pegawai Toko");
            map[71501447u] = new NpcPedModelProfile(71501447u, "csb_car3guy1", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[327394568u] = new NpcPedModelProfile(327394568u, "csb_car3guy2", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[2362341647u] = new NpcPedModelProfile(2362341647u, "cs_carbuyer", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[3935738944u] = new NpcPedModelProfile(3935738944u, "cs_casey", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Casey");
            map[2739391114u] = new NpcPedModelProfile(2739391114u, "csb_chef", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Koki Dapur");
            map[2925257274u] = new NpcPedModelProfile(2925257274u, "csb_chef2", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Koki Dapur");
            map[2831296918u] = new NpcPedModelProfile(2831296918u, "csb_chin_goon", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Triad");
            map[3687553076u] = new NpcPedModelProfile(3687553076u, "cs_clay", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Clay Simons (The Lost)");
            map[3404326357u] = new NpcPedModelProfile(3404326357u, "csb_cletus", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Cletus");
            map[2595446627u] = new NpcPedModelProfile(2595446627u, "csb_cop", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Petugas Polisi LSPD");
            map[3253960934u] = new NpcPedModelProfile(3253960934u, "cs_chrisformage", NpcPedSocialGroup.CultSpiritual, NpcAgeBracket.Middle, "Pengikut Sekte Epsilon", "Cris Formage");
            map[2756669323u] = new NpcPedModelProfile(2756669323u, "csb_customer", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[216536661u] = new NpcPedModelProfile(216536661u, "cs_dale", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Dale");
            map[2240226444u] = new NpcPedModelProfile(2240226444u, "cs_davenorton", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Petugas Polisi LSPD", "Dave Norton");
            map[3973074921u] = new NpcPedModelProfile(3973074921u, "cs_debra", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Debra");
            map[1870669624u] = new NpcPedModelProfile(1870669624u, "cs_denise", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Denise");
            map[3045926185u] = new NpcPedModelProfile(3045926185u, "csb_denise_friend", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Denise's Friend");
            map[788622594u] = new NpcPedModelProfile(788622594u, "cs_devin", NpcPedSocialGroup.Elite, NpcAgeBracket.Middle, "Sosialita Rockford Hills", "Devin");
            map[1635617250u] = new NpcPedModelProfile(1635617250u, "csb_popov", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Dima Popov");
            map[1198698306u] = new NpcPedModelProfile(1198698306u, "cs_dom", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Middle, "Pengunjung Pantai Vespucci", "Dom Beasley");
            map[2745392175u] = new NpcPedModelProfile(2745392175u, "cs_drfriedlander", NpcPedSocialGroup.EmergencyMedical, NpcAgeBracket.Middle, "Dokter", "Dr. Friedlander");
            map[2349847778u] = new NpcPedModelProfile(2349847778u, "cs_tomepsilon", NpcPedSocialGroup.CultSpiritual, NpcAgeBracket.Middle, "Pengikut Sekte Epsilon", "Epsilon Tom");
            map[1191403201u] = new NpcPedModelProfile(1191403201u, "cs_fabien", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Fabien");
            map[3263172030u] = new NpcPedModelProfile(3263172030u, "csb_ramp_gang", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Jalanan");
            map[3284966005u] = new NpcPedModelProfile(3284966005u, "cs_mrk", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Ferdinand Kerimov (Mr. K)");
            map[1482427218u] = new NpcPedModelProfile(1482427218u, "cs_fbisuit_01", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Petugas Polisi LSPD");
            map[103106535u] = new NpcPedModelProfile(103106535u, "cs_floyd", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Pekerja Pelabuhan", "Floyd Hebert");
            map[466359675u] = new NpcPedModelProfile(466359675u, "csb_fos_rep", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[2727244247u] = new NpcPedModelProfile(2727244247u, "csb_g", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Gerald");
            map[2058033618u] = new NpcPedModelProfile(2058033618u, "csb_groom", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[3898166818u] = new NpcPedModelProfile(3898166818u, "csb_grove_str_dlr", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Families");
            map[261428209u] = new NpcPedModelProfile(261428209u, "cs_guadalope", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Guadalope");
            map[3272931111u] = new NpcPedModelProfile(3272931111u, "cs_gurk", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Gurk");
            map[3969814300u] = new NpcPedModelProfile(3969814300u, "csb_hao", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Mekanik Bengkel", "Hao");
            map[2240582840u] = new NpcPedModelProfile(2240582840u, "csb_ramp_hic", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Pinggiran Blaine County");
            map[569740212u] = new NpcPedModelProfile(569740212u, "csb_ramp_hipster", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "Anak Indie / Hipster");
            map[1863555924u] = new NpcPedModelProfile(1863555924u, "csb_hugh", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Hugh Welsh");
            map[1531218220u] = new NpcPedModelProfile(1531218220u, "cs_hunter", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Hunter");
            map[3812756443u] = new NpcPedModelProfile(3812756443u, "csb_imran", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Imran Shinowa");
            map[1153203121u] = new NpcPedModelProfile(1153203121u, "csb_jackhowitzer", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Jack Howitzer");
            map[808778210u] = new NpcPedModelProfile(808778210u, "cs_janet", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Janet");
            map[3254803008u] = new NpcPedModelProfile(3254803008u, "csb_janitor", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Petugas Kebersihan");
            map[1145088004u] = new NpcPedModelProfile(1145088004u, "cs_jewelass", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Staf Toko Perhiasan");
            map[60192701u] = new NpcPedModelProfile(60192701u, "cs_jimmyboston", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Jimmy Boston");
            map[3100414644u] = new NpcPedModelProfile(3100414644u, "cs_jimmydisanto", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Jimmy De Santa");
            map[4203395201u] = new NpcPedModelProfile(4203395201u, "cs_johnnyklebitz", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Johnny Klebitz");
            map[1167549130u] = new NpcPedModelProfile(1167549130u, "cs_josef", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Josef");
            map[1158606749u] = new NpcPedModelProfile(1158606749u, "cs_josh", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Josh");
            map[1269774364u] = new NpcPedModelProfile(1269774364u, "cs_karen_daniels", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Petugas Polisi LSPD", "Karen Daniels");
            map[1162230285u] = new NpcPedModelProfile(1162230285u, "cs_lamardavis", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Lamar Davis");
            map[949295643u] = new NpcPedModelProfile(949295643u, "cs_lazlow", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "Anak Indie / Hipster", "Lazlow");
            map[3046438339u] = new NpcPedModelProfile(3046438339u, "cs_lestercrest", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Eksekutif Bisnis", "Lester Crest");
            map[1918178165u] = new NpcPedModelProfile(1918178165u, "cs_lifeinvad_01", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Karyawan Tech Lifeinvader");
            map[1477887514u] = new NpcPedModelProfile(1477887514u, "cs_magenta", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[4222842058u] = new NpcPedModelProfile(4222842058u, "cs_manuel", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Manuel");
            map[1634506681u] = new NpcPedModelProfile(1634506681u, "csb_ramp_marine", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Middle, "Tentara / Marinir");
            map[1464721716u] = new NpcPedModelProfile(1464721716u, "cs_marnie", NpcPedSocialGroup.CultSpiritual, NpcAgeBracket.Middle, "Figur Spiritual Jalanan", "Marnie Allen");
            map[1129928304u] = new NpcPedModelProfile(1129928304u, "cs_martinmadrazo", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Martin Madrazo");
            map[161007533u] = new NpcPedModelProfile(161007533u, "cs_maryann", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Middle, "Pengunjung Pantai Vespucci", "Mary-Ann Quinn");
            map[3166991819u] = new NpcPedModelProfile(3166991819u, "csb_maude", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Maude");
            map[411081129u] = new NpcPedModelProfile(411081129u, "csb_rashcosvki", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Maxim Rashkovsky");
            map[1631478380u] = new NpcPedModelProfile(1631478380u, "csb_mweather", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Middle, "Tentara Bayaran Merryweather");
            map[4132362192u] = new NpcPedModelProfile(4132362192u, "csb_ramp_mex", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[1890499016u] = new NpcPedModelProfile(1890499016u, "cs_michelle", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Michelle");
            map[3077190415u] = new NpcPedModelProfile(3077190415u, "cs_milton", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Milton McIlroy");
            map[4036845097u] = new NpcPedModelProfile(4036845097u, "cs_joeminuteman", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Minuteman Joe");
            map[1167167044u] = new NpcPedModelProfile(1167167044u, "cs_molly", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Molly");
            map[2560490906u] = new NpcPedModelProfile(2560490906u, "csb_money", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[1270514905u] = new NpcPedModelProfile(1270514905u, "cs_movpremf_01", NpcPedSocialGroup.Elite, NpcAgeBracket.Middle, "Selebriti Vinewood");
            map[2372398717u] = new NpcPedModelProfile(2372398717u, "cs_movpremmale", NpcPedSocialGroup.Elite, NpcAgeBracket.Middle, "Selebriti Vinewood");
            map[3422397391u] = new NpcPedModelProfile(3422397391u, "cs_mrsphillips", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Mrs. Phillips");
            map[2642001958u] = new NpcPedModelProfile(2642001958u, "csb_mrs_r", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Mrs. Rackman");
            map[1334976110u] = new NpcPedModelProfile(1334976110u, "cs_mrs_thornhill", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Mrs. Thornhill");
            map[1325314544u] = new NpcPedModelProfile(1325314544u, "cs_natalia", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Natalia");
            map[2023152276u] = new NpcPedModelProfile(2023152276u, "cs_nervousron", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Nervous Ron");
            map[3779566603u] = new NpcPedModelProfile(3779566603u, "cs_nigel", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Nigel");
            map[518814684u] = new NpcPedModelProfile(518814684u, "cs_old_man1a", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[2566514544u] = new NpcPedModelProfile(2566514544u, "cs_old_man2", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[2339419141u] = new NpcPedModelProfile(2339419141u, "cs_omega", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Omega");
            map[3235579087u] = new NpcPedModelProfile(3235579087u, "csb_ortega", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Ortega");
            map[4095687067u] = new NpcPedModelProfile(4095687067u, "csb_oscar", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Oscar");
            map[1528799427u] = new NpcPedModelProfile(1528799427u, "csb_paige", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Eksekutif Bisnis", "Paige Harris");
            map[3750433537u] = new NpcPedModelProfile(3750433537u, "cs_patricia", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Patricia");
            map[1012965715u] = new NpcPedModelProfile(1012965715u, "cs_dreyfuss", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Peter Dreyfuss");
            map[793443893u] = new NpcPedModelProfile(793443893u, "csb_porndudes", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[1299047806u] = new NpcPedModelProfile(1299047806u, "cs_priest", NpcPedSocialGroup.CultSpiritual, NpcAgeBracket.Middle, "Pendeta");
            map[4027271643u] = new NpcPedModelProfile(4027271643u, "csb_prologuedriver", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[2141384740u] = new NpcPedModelProfile(2141384740u, "csb_prolsec", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Middle, "Petugas Keamanan");
            map[512955554u] = new NpcPedModelProfile(512955554u, "cs_prolsec_02", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Middle, "Petugas Keamanan");
            map[776079908u] = new NpcPedModelProfile(776079908u, "csb_reporter", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "Reporter Berita");
            map[2858686092u] = new NpcPedModelProfile(2858686092u, "csb_roccopelosi", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Petugas Polisi LSPD");
            map[1179785778u] = new NpcPedModelProfile(1179785778u, "cs_russiandrunk", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[2346790124u] = new NpcPedModelProfile(2346790124u, "csb_screen_writer", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Penulis Skenario");
            map[3230888450u] = new NpcPedModelProfile(3230888450u, "cs_siemonyetarian", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Dealer Mobil", "Simeon Yetarian");
            map[4140949582u] = new NpcPedModelProfile(4140949582u, "cs_solomon", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Sutradara / Produser Film", "Solomon Richards");
            map[2766184958u] = new NpcPedModelProfile(2766184958u, "cs_stevehains", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Petugas Polisi LSPD", "Steve Haines");
            map[2302502917u] = new NpcPedModelProfile(2302502917u, "cs_stretch", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Stretch");
            map[2934601397u] = new NpcPedModelProfile(2934601397u, "csb_stripper_01", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Middle, "Penari Klub Malam");
            map[2168724337u] = new NpcPedModelProfile(2168724337u, "csb_stripper_02", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Middle, "Penari Klub Malam");
            map[1123963760u] = new NpcPedModelProfile(1123963760u, "cs_tanisha", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Tanisha");
            map[2288257085u] = new NpcPedModelProfile(2288257085u, "cs_taocheng", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Tao Cheng");
            map[650034742u] = new NpcPedModelProfile(650034742u, "cs_taocheng2", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Tao Cheng (Casino)");
            map[1397974313u] = new NpcPedModelProfile(1397974313u, "cs_taostranslator", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[3017289007u] = new NpcPedModelProfile(3017289007u, "cs_taostranslator2", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[1545995274u] = new NpcPedModelProfile(1545995274u, "cs_tenniscoach", NpcPedSocialGroup.Elite, NpcAgeBracket.Middle, "Petenis Klub Elit");
            map[978452933u] = new NpcPedModelProfile(978452933u, "cs_terry", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Terry");
            map[1776856003u] = new NpcPedModelProfile(1776856003u, "cs_tom", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Tom");
            map[3488666811u] = new NpcPedModelProfile(3488666811u, "csb_tomcasino", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Staf Manajemen Kasino", "Tom Connors");
            map[1665391897u] = new NpcPedModelProfile(1665391897u, "csb_tonya", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Tonya");
            map[4086880849u] = new NpcPedModelProfile(4086880849u, "csb_thornton", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Eksekutif Bisnis", "Thornton Duggan");
            map[101298480u] = new NpcPedModelProfile(101298480u, "cs_tracydisanto", NpcPedSocialGroup.Elite, NpcAgeBracket.Middle, "Sosialita Rockford Hills", "Tracey De Santa");
            map[3727243251u] = new NpcPedModelProfile(3727243251u, "csb_trafficwarden", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Petugas Lalu Lintas");
            map[4017642090u] = new NpcPedModelProfile(4017642090u, "csb_undercover", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Polisi Penyamaran");
            map[1798879480u] = new NpcPedModelProfile(1798879480u, "cs_paper", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[1224690857u] = new NpcPedModelProfile(1224690857u, "csb_vagspeak", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Vagos");
            map[520636071u] = new NpcPedModelProfile(520636071u, "csb_vincent", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Vincent (Casino)");
            map[3529955798u] = new NpcPedModelProfile(3529955798u, "cs_wade", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Wade");
            map[819699067u] = new NpcPedModelProfile(819699067u, "cs_chengsr", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Wei Cheng");
            map[3937184496u] = new NpcPedModelProfile(3937184496u, "cs_zimbor", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Zimbor");
            map[1835399538u] = new NpcPedModelProfile(1835399538u, "csb_djblamadon", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "DJ Klub Malam", "DJ Black Madonna");
            map[3957337349u] = new NpcPedModelProfile(3957337349u, "csb_dix", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Dixon");
            map[3533210174u] = new NpcPedModelProfile(3533210174u, "csb_englishdave", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "Anak Indie / Hipster", "English Dave");
            map[1598839101u] = new NpcPedModelProfile(1598839101u, "cs_lazlow_2", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "Anak Indie / Hipster", "Lazlow");
            map[1324952405u] = new NpcPedModelProfile(1324952405u, "csb_sol", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Solomun");
            map[3392144504u] = new NpcPedModelProfile(3392144504u, "csb_talcc", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Tale of Us");
            map[3785408493u] = new NpcPedModelProfile(3785408493u, "csb_talmm", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Tale of Us");
            map[1566545691u] = new NpcPedModelProfile(1566545691u, "csb_tonyprince", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "Anak Indie / Hipster", "Tony Prince");
            map[1925887591u] = new NpcPedModelProfile(1925887591u, "csb_alan", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Alan Jerome");
            map[2006035933u] = new NpcPedModelProfile(2006035933u, "csb_bryony", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Bryony");
            map[592225333u] = new NpcPedModelProfile(592225333u, "csb_celeb_01", NpcPedSocialGroup.Elite, NpcAgeBracket.Middle, "Selebriti Vinewood");
            map[345107131u] = new NpcPedModelProfile(345107131u, "csb_georginacheng", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Georgina Cheng");
            map[1064198787u] = new NpcPedModelProfile(1064198787u, "csb_huang", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Huang");
            map[2782957088u] = new NpcPedModelProfile(2782957088u, "csb_vincent_2", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Vincent (Casino)");
            map[1437043119u] = new NpcPedModelProfile(1437043119u, "csb_wendy", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Wendy");
            map[1836024091u] = new NpcPedModelProfile(1836024091u, "cs_jimmydisanto2", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Jimmy De Santa");
            map[496317824u] = new NpcPedModelProfile(496317824u, "cs_lestercrest_3", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Eksekutif Bisnis", "Lester Crest");
            map[361513884u] = new NpcPedModelProfile(361513884u, "g_f_y_ballas_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Ballas");
            map[1309468115u] = new NpcPedModelProfile(1309468115u, "g_f_y_families_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Families");
            map[2225189146u] = new NpcPedModelProfile(2225189146u, "g_f_importexport_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Jalanan");
            map[4250220510u] = new NpcPedModelProfile(4250220510u, "g_f_y_lost_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Biker The Lost MC");
            map[1520708641u] = new NpcPedModelProfile(1520708641u, "g_f_y_vagos_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Vagos");
            map[3164785898u] = new NpcPedModelProfile(3164785898u, "g_m_importexport_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Jalanan");
            map[4058522530u] = new NpcPedModelProfile(4058522530u, "g_m_m_armboss_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Mafia Armenia");
            map[4255728232u] = new NpcPedModelProfile(4255728232u, "g_m_m_armgoon_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Mafia Armenia");
            map[3310258058u] = new NpcPedModelProfile(3310258058u, "g_m_y_armgoon_02", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Mafia Armenia");
            map[3882958867u] = new NpcPedModelProfile(3882958867u, "g_m_m_armlieut_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Mafia Armenia");
            map[1752208920u] = new NpcPedModelProfile(1752208920u, "g_m_y_azteca_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Aztecas");
            map[4096714883u] = new NpcPedModelProfile(4096714883u, "g_m_y_ballaeast_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Ballas");
            map[588969535u] = new NpcPedModelProfile(588969535u, "g_m_y_ballaorig_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Ballas");
            map[599294057u] = new NpcPedModelProfile(599294057u, "g_m_y_ballasout_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Ballas");
            map[1020431539u] = new NpcPedModelProfile(1020431539u, "g_m_m_casrn_01", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Middle, "Petugas Keamanan");
            map[4128603535u] = new NpcPedModelProfile(4128603535u, "g_m_m_chemwork_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Pekerja Pabrik Kimia");
            map[3118269184u] = new NpcPedModelProfile(3118269184u, "g_m_m_chiboss_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Triad");
            map[2119136831u] = new NpcPedModelProfile(2119136831u, "g_m_m_chigoon_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Triad");
            map[4285659174u] = new NpcPedModelProfile(4285659174u, "g_m_m_chigoon_02", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Triad");
            map[275618457u] = new NpcPedModelProfile(275618457u, "g_m_m_chicold_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Triad");
            map[3896218551u] = new NpcPedModelProfile(3896218551u, "g_m_y_famca_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Families");
            map[3681718840u] = new NpcPedModelProfile(3681718840u, "g_m_y_famdnf_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Families");
            map[2217749257u] = new NpcPedModelProfile(2217749257u, "g_m_y_famfor_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Families");
            map[891945583u] = new NpcPedModelProfile(891945583u, "g_m_m_korboss_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Mafia Korea");
            map[2093736314u] = new NpcPedModelProfile(2093736314u, "g_m_y_korlieut_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Mafia Korea");
            map[611648169u] = new NpcPedModelProfile(611648169u, "g_m_y_korean_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Mafia Korea");
            map[2414729609u] = new NpcPedModelProfile(2414729609u, "g_m_y_korean_02", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Mafia Korea");
            map[1466037421u] = new NpcPedModelProfile(1466037421u, "g_m_m_mexboss_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Jalanan");
            map[1226102803u] = new NpcPedModelProfile(1226102803u, "g_m_m_mexboss_02", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Jalanan");
            map[3185399110u] = new NpcPedModelProfile(3185399110u, "g_m_y_mexgang_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Jalanan");
            map[653210662u] = new NpcPedModelProfile(653210662u, "g_m_y_mexgoon_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Jalanan");
            map[832784782u] = new NpcPedModelProfile(832784782u, "g_m_y_mexgoon_02", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Jalanan");
            map[2521633500u] = new NpcPedModelProfile(2521633500u, "g_m_y_mexgoon_03", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Jalanan");
            map[1329576454u] = new NpcPedModelProfile(1329576454u, "g_m_y_pologoon_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Jalanan");
            map[2733138262u] = new NpcPedModelProfile(2733138262u, "g_m_y_pologoon_02", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Jalanan");
            map[2422005962u] = new NpcPedModelProfile(2422005962u, "g_m_y_salvaboss_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Marabunta");
            map[663522487u] = new NpcPedModelProfile(663522487u, "g_m_y_salvagoon_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Vagos");
            map[846439045u] = new NpcPedModelProfile(846439045u, "g_m_y_salvagoon_02", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Vagos");
            map[62440720u] = new NpcPedModelProfile(62440720u, "g_m_y_salvagoon_03", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Vagos");
            map[4246489531u] = new NpcPedModelProfile(4246489531u, "g_m_y_strpunk_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Jalanan");
            map[228715206u] = new NpcPedModelProfile(228715206u, "g_m_y_strpunk_02", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Jalanan");
            map[1330042375u] = new NpcPedModelProfile(1330042375u, "g_m_y_lost_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Biker The Lost MC");
            map[1032073858u] = new NpcPedModelProfile(1032073858u, "g_m_y_lost_02", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Biker The Lost MC");
            map[850468060u] = new NpcPedModelProfile(850468060u, "g_m_y_lost_03", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Biker The Lost MC");
            map[1074457665u] = new NpcPedModelProfile(1074457665u, "ig_abigail", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Abigail Mathers");
            map[610988552u] = new NpcPedModelProfile(610988552u, "ig_agent", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Agen Federal");
            map[1855569864u] = new NpcPedModelProfile(1855569864u, "ig_agatha", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Eksekutif Bisnis", "Agatha Baker");
            map[3088269167u] = new NpcPedModelProfile(3088269167u, "ig_avery", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Eksekutif Bisnis", "Avery Duggan");
            map[4227433577u] = new NpcPedModelProfile(4227433577u, "ig_mp_agent14", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Agen Federal");
            map[1830688247u] = new NpcPedModelProfile(1830688247u, "ig_amandatownley", NpcPedSocialGroup.Elite, NpcAgeBracket.Middle, "Sosialita Rockford Hills", "Amanda De Santa");
            map[1206185632u] = new NpcPedModelProfile(1206185632u, "ig_andreas", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Andreas Sanchez");
            map[2129936603u] = new NpcPedModelProfile(2129936603u, "ig_ashley", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Ashley Butler");
            map[4242698434u] = new NpcPedModelProfile(4242698434u, "ig_avon", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Avon Hertz");
            map[2802535058u] = new NpcPedModelProfile(2802535058u, "ig_ballasog", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Ballas");
            map[3300333010u] = new NpcPedModelProfile(3300333010u, "ig_benny", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Mekanik Bengkel", "Benny");
            map[2426248831u] = new NpcPedModelProfile(2426248831u, "ig_bankman", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Manajer Bank");
            map[797459875u] = new NpcPedModelProfile(797459875u, "ig_barry", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Barry");
            map[1464257942u] = new NpcPedModelProfile(1464257942u, "ig_bestmen", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[3181518428u] = new NpcPedModelProfile(3181518428u, "ig_beverly", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Beverly Felton");
            map[3893268832u] = new NpcPedModelProfile(3893268832u, "ig_brucie2", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Brucie Kibbutz");
            map[1641334641u] = new NpcPedModelProfile(1641334641u, "ig_orleans", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Bigfoot");
            map[3183167778u] = new NpcPedModelProfile(3183167778u, "ig_brad", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Brad");
            map[1633872967u] = new NpcPedModelProfile(1633872967u, "ig_bride", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[2230970679u] = new NpcPedModelProfile(2230970679u, "ig_car3guy1", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[1975732938u] = new NpcPedModelProfile(1975732938u, "ig_car3guy2", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[3774489940u] = new NpcPedModelProfile(3774489940u, "ig_casey", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Casey");
            map[1240128502u] = new NpcPedModelProfile(1240128502u, "ig_chef", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Koki Dapur");
            map[2240322243u] = new NpcPedModelProfile(2240322243u, "ig_chef2", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Koki Dapur");
            map[2634057640u] = new NpcPedModelProfile(2634057640u, "ig_claypain", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Clay Jackson");
            map[1825562762u] = new NpcPedModelProfile(1825562762u, "ig_clay", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Clay Simons");
            map[3865252245u] = new NpcPedModelProfile(3865252245u, "ig_cletus", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Cletus");
            map[678319271u] = new NpcPedModelProfile(678319271u, "ig_chrisformage", NpcPedSocialGroup.CultSpiritual, NpcAgeBracket.Middle, "Pengikut Sekte Epsilon", "Cris Formage");
            map[1182012905u] = new NpcPedModelProfile(1182012905u, "ig_dale", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Dale");
            map[365775923u] = new NpcPedModelProfile(365775923u, "ig_davenorton", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Petugas Polisi LSPD", "Dave Norton");
            map[2181772221u] = new NpcPedModelProfile(2181772221u, "ig_denise", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Denise");
            map[1952555184u] = new NpcPedModelProfile(1952555184u, "ig_devin", NpcPedSocialGroup.Elite, NpcAgeBracket.Middle, "Sosialita Rockford Hills", "Devin Weston");
            map[645279998u] = new NpcPedModelProfile(645279998u, "ig_popov", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Dima Popov");
            map[2620240008u] = new NpcPedModelProfile(2620240008u, "ig_dom", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Middle, "Pengunjung Pantai Vespucci", "Dom Beasley");
            map[3422293493u] = new NpcPedModelProfile(3422293493u, "ig_drfriedlander", NpcPedSocialGroup.EmergencyMedical, NpcAgeBracket.Middle, "Dokter", "Dr. Friedlander");
            map[3447159466u] = new NpcPedModelProfile(3447159466u, "ig_tomepsilon", NpcPedSocialGroup.CultSpiritual, NpcAgeBracket.Middle, "Pengikut Sekte Epsilon", "Epsilon Tom");
            map[3499148112u] = new NpcPedModelProfile(3499148112u, "ig_fabien", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Fabien");
            map[3845001836u] = new NpcPedModelProfile(3845001836u, "ig_ramp_gang", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Jalanan");
            map[3990661997u] = new NpcPedModelProfile(3990661997u, "ig_mrk", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Ferdinand Kerimov");
            map[988062523u] = new NpcPedModelProfile(988062523u, "ig_fbisuit_01", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Petugas Polisi LSPD");
            map[2981205682u] = new NpcPedModelProfile(2981205682u, "ig_floyd", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Pekerja Pelabuhan", "Floyd Hebert");
            map[2216405299u] = new NpcPedModelProfile(2216405299u, "ig_g", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Gerald");
            map[4274948997u] = new NpcPedModelProfile(4274948997u, "ig_groom", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[1704428387u] = new NpcPedModelProfile(1704428387u, "ig_hao", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Mekanik Bengkel", "Hao");
            map[1165307954u] = new NpcPedModelProfile(1165307954u, "ig_ramp_hic", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Pinggiran Blaine County");
            map[3740245870u] = new NpcPedModelProfile(3740245870u, "ig_ramp_hipster", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "Anak Indie / Hipster");
            map[3457361118u] = new NpcPedModelProfile(3457361118u, "ig_hunter", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Hunter");
            map[225287241u] = new NpcPedModelProfile(225287241u, "ig_janet", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Janet");
            map[2050158196u] = new NpcPedModelProfile(2050158196u, "ig_jay_norris", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Jay Norris");
            map[257763003u] = new NpcPedModelProfile(257763003u, "ig_jewelass", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Staf Toko Perhiasan");
            map[3986688045u] = new NpcPedModelProfile(3986688045u, "ig_jimmyboston", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Jimmy Boston");
            map[1459905209u] = new NpcPedModelProfile(1459905209u, "ig_jimmydisanto", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Jimmy De Santa");
            map[2278195374u] = new NpcPedModelProfile(2278195374u, "ig_johnnyklebitz", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Johnny Klebitz");
            map[3776618420u] = new NpcPedModelProfile(3776618420u, "ig_josef", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Josef");
            map[2040438510u] = new NpcPedModelProfile(2040438510u, "ig_josh", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Josh");
            map[3948009817u] = new NpcPedModelProfile(3948009817u, "ig_karen_daniels", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Petugas Polisi LSPD", "Karen Daniels");
            map[1530648845u] = new NpcPedModelProfile(1530648845u, "ig_kerrymcintosh", NpcPedSocialGroup.Elite, NpcAgeBracket.Middle, "Sosialita Rockford Hills", "Kerry McIntosh");
            map[1706635382u] = new NpcPedModelProfile(1706635382u, "ig_lamardavis", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Lamar Davis");
            map[3756278757u] = new NpcPedModelProfile(3756278757u, "ig_lazlow", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "Anak Indie / Hipster", "Lazlow");
            map[1302784073u] = new NpcPedModelProfile(1302784073u, "ig_lestercrest", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Eksekutif Bisnis", "Lester Crest");
            map[1849883942u] = new NpcPedModelProfile(1849883942u, "ig_lestercrest_2", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Eksekutif Bisnis", "Lester Crest");
            map[1401530684u] = new NpcPedModelProfile(1401530684u, "ig_lifeinvad_01", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Karyawan Tech Lifeinvader");
            map[666718676u] = new NpcPedModelProfile(666718676u, "ig_lifeinvad_02", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Karyawan Tech Lifeinvader");
            map[4242313482u] = new NpcPedModelProfile(4242313482u, "ig_magenta", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[4248931856u] = new NpcPedModelProfile(4248931856u, "ig_manuel", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Manuel");
            map[411185872u] = new NpcPedModelProfile(411185872u, "ig_marnie", NpcPedSocialGroup.CultSpiritual, NpcAgeBracket.Middle, "Figur Spiritual Jalanan", "Marnie Allen");
            map[2741999622u] = new NpcPedModelProfile(2741999622u, "ig_maryann", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Middle, "Pengunjung Pantai Vespucci", "Mary-Ann Quinn");
            map[1005070462u] = new NpcPedModelProfile(1005070462u, "ig_maude", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Maude");
            map[940330470u] = new NpcPedModelProfile(940330470u, "ig_rashcosvki", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Maxim Rashkovsky");
            map[3870061732u] = new NpcPedModelProfile(3870061732u, "ig_ramp_mex", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[3214308084u] = new NpcPedModelProfile(3214308084u, "ig_michelle", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Michelle");
            map[3408943538u] = new NpcPedModelProfile(3408943538u, "ig_milton", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Milton McIlroy");
            map[3189787803u] = new NpcPedModelProfile(3189787803u, "ig_joeminuteman", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Minuteman Joe");
            map[4055673113u] = new NpcPedModelProfile(4055673113u, "ig_malc", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Malc");
            map[2936266209u] = new NpcPedModelProfile(2936266209u, "ig_molly", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Molly");
            map[939183526u] = new NpcPedModelProfile(939183526u, "ig_money", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[946007720u] = new NpcPedModelProfile(946007720u, "ig_mrsphillips", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Mrs. Phillips");
            map[503621995u] = new NpcPedModelProfile(503621995u, "ig_mrs_thornhill", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Mrs. Thornhill");
            map[3726105915u] = new NpcPedModelProfile(3726105915u, "ig_natalia", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Natalia");
            map[3170921201u] = new NpcPedModelProfile(3170921201u, "ig_nervousron", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Nervous Ron");
            map[3367442045u] = new NpcPedModelProfile(3367442045u, "ig_nigel", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Nigel");
            map[1906124788u] = new NpcPedModelProfile(1906124788u, "ig_old_man1a", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[4011150407u] = new NpcPedModelProfile(4011150407u, "ig_old_man2", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[1625728984u] = new NpcPedModelProfile(1625728984u, "ig_omega", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Omega");
            map[768005095u] = new NpcPedModelProfile(768005095u, "ig_oneil", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[648372919u] = new NpcPedModelProfile(648372919u, "ig_ortega", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Ortega");
            map[357551935u] = new NpcPedModelProfile(357551935u, "ig_paige", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Eksekutif Bisnis", "Paige Harris");
            map[3312325004u] = new NpcPedModelProfile(3312325004u, "ig_patricia", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Patricia");
            map[3666413874u] = new NpcPedModelProfile(3666413874u, "ig_dreyfuss", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Peter Dreyfuss");
            map[1681385341u] = new NpcPedModelProfile(1681385341u, "ig_priest", NpcPedSocialGroup.CultSpiritual, NpcAgeBracket.Middle, "Pendeta");
            map[666086773u] = new NpcPedModelProfile(666086773u, "ig_prolsec_02", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Middle, "Petugas Keamanan");
            map[3585757951u] = new NpcPedModelProfile(3585757951u, "ig_roccopelosi", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Petugas Polisi LSPD");
            map[1024089777u] = new NpcPedModelProfile(1024089777u, "ig_russiandrunk", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[4293277303u] = new NpcPedModelProfile(4293277303u, "ig_screen_writer", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Penulis Skenario");
            map[1283141381u] = new NpcPedModelProfile(1283141381u, "ig_siemonyetarian", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Dealer Mobil", "Simeon Yetarian");
            map[2260598310u] = new NpcPedModelProfile(2260598310u, "ig_solomon", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Sutradara / Produser Film", "Solomon Richards");
            map[941695432u] = new NpcPedModelProfile(941695432u, "ig_stevehains", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Petugas Polisi LSPD", "Steve Haines");
            map[915948376u] = new NpcPedModelProfile(915948376u, "ig_stretch", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Stretch");
            map[3885222120u] = new NpcPedModelProfile(3885222120u, "ig_talina", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Talina");
            map[226559113u] = new NpcPedModelProfile(226559113u, "ig_tanisha", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Tanisha");
            map[3697041061u] = new NpcPedModelProfile(3697041061u, "ig_taocheng", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Tao Cheng");
            map[1506159504u] = new NpcPedModelProfile(1506159504u, "ig_taocheng2", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Tao Cheng");
            map[2089096292u] = new NpcPedModelProfile(2089096292u, "ig_taostranslator", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[3828553631u] = new NpcPedModelProfile(3828553631u, "ig_taostranslator2", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[2721800023u] = new NpcPedModelProfile(2721800023u, "ig_tenniscoach", NpcPedSocialGroup.Elite, NpcAgeBracket.Middle, "Petenis Klub Elit");
            map[1728056212u] = new NpcPedModelProfile(1728056212u, "ig_terry", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Terry");
            map[3402126148u] = new NpcPedModelProfile(3402126148u, "ig_tonya", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Tonya");
            map[3728026165u] = new NpcPedModelProfile(3728026165u, "ig_tracydisanto", NpcPedSocialGroup.Elite, NpcAgeBracket.Middle, "Sosialita Rockford Hills", "Tracey De Santa");
            map[1461287021u] = new NpcPedModelProfile(1461287021u, "ig_trafficwarden", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Petugas Lalu Lintas");
            map[1382414087u] = new NpcPedModelProfile(1382414087u, "ig_tylerdix", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Tyler Dixon");
            map[2577072326u] = new NpcPedModelProfile(2577072326u, "ig_paper", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[4194109068u] = new NpcPedModelProfile(4194109068u, "ig_vagspeak", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Vagos");
            map[2459507570u] = new NpcPedModelProfile(2459507570u, "ig_wade", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Wade");
            map[2867128955u] = new NpcPedModelProfile(2867128955u, "ig_chengsr", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Wei Cheng");
            map[188012277u] = new NpcPedModelProfile(188012277u, "ig_zimbor", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Zimbor");
            map[4219210853u] = new NpcPedModelProfile(4219210853u, "ig_djblamadon", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "DJ Klub Malam", "DJ Black Madonna");
            map[3057799231u] = new NpcPedModelProfile(3057799231u, "ig_djblamryans", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "DJ Klub Malam", "DJ Ryan S");
            map[914073350u] = new NpcPedModelProfile(914073350u, "ig_djblamrupert", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "DJ Klub Malam", "DJ Rupert");
            map[4221366718u] = new NpcPedModelProfile(4221366718u, "ig_djdixmanager", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "DJ Klub Malam");
            map[1241432569u] = new NpcPedModelProfile(1241432569u, "ig_djsolfotios", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "DJ Klub Malam", "DJ Fotios");
            map[2486302027u] = new NpcPedModelProfile(2486302027u, "ig_djsoljakob", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "DJ Klub Malam", "DJ Jakob");
            map[795497466u] = new NpcPedModelProfile(795497466u, "ig_djsolmike", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "DJ Klub Malam", "DJ Mike T");
            map[1194880004u] = new NpcPedModelProfile(1194880004u, "ig_djsolrobt", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "DJ Klub Malam", "DJ Rob T");
            map[2972453492u] = new NpcPedModelProfile(2972453492u, "ig_djtalaurelia", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "DJ Klub Malam", "DJ Aurelia");
            map[2787461577u] = new NpcPedModelProfile(2787461577u, "ig_djtalignazio", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "DJ Klub Malam", "DJ Ignazio");
            map[4207997581u] = new NpcPedModelProfile(4207997581u, "ig_dix", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Dixon");
            map[205318924u] = new NpcPedModelProfile(205318924u, "ig_englishdave", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "Anak Indie / Hipster", "English Dave");
            map[2580849741u] = new NpcPedModelProfile(2580849741u, "ig_djgeneric_01", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "DJ Klub Malam");
            map[1135976220u] = new NpcPedModelProfile(1135976220u, "ig_jimmyboston_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Jimmy Boston");
            map[3628252818u] = new NpcPedModelProfile(3628252818u, "ig_kerrymcintosh_02", NpcPedSocialGroup.Elite, NpcAgeBracket.Middle, "Sosialita Rockford Hills", "Kerry McIntosh");
            map[3426139884u] = new NpcPedModelProfile(3426139884u, "ig_lacey_jones_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Lacy Jones");
            map[2231650028u] = new NpcPedModelProfile(2231650028u, "ig_lazlow_2", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "Anak Indie / Hipster", "Lazlow");
            map[3786117468u] = new NpcPedModelProfile(3786117468u, "ig_sol", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Solomun");
            map[2123514453u] = new NpcPedModelProfile(2123514453u, "ig_djsolmanager", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "DJ Klub Malam");
            map[3828621987u] = new NpcPedModelProfile(3828621987u, "ig_talcc", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Tale of Us");
            map[1182156569u] = new NpcPedModelProfile(1182156569u, "ig_talmm", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Tale of Us");
            map[1511543927u] = new NpcPedModelProfile(1511543927u, "ig_tylerdix_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Tyler Dixon");
            map[761829301u] = new NpcPedModelProfile(761829301u, "ig_tonyprince", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "Anak Indie / Hipster", "Tony Prince");
            map[1476581877u] = new NpcPedModelProfile(1476581877u, "ig_sacha", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Sacha Yetarian");
            map[2482949079u] = new NpcPedModelProfile(2482949079u, "ig_thornton", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Eksekutif Bisnis", "Thornton Duggan");
            map[55858852u] = new NpcPedModelProfile(55858852u, "ig_tomcasino", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Staf Manajemen Kasino", "Tom Connors");
            map[736659122u] = new NpcPedModelProfile(736659122u, "ig_vincent", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Vincent");
            map[3676106820u] = new NpcPedModelProfile(3676106820u, "ig_celeb_01", NpcPedSocialGroup.Elite, NpcAgeBracket.Middle, "Selebriti Vinewood");
            map[4014713647u] = new NpcPedModelProfile(4014713647u, "ig_georginacheng", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Georgina Cheng");
            map[3218252083u] = new NpcPedModelProfile(3218252083u, "ig_huang", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Huang");
            map[2217591510u] = new NpcPedModelProfile(2217591510u, "ig_jimmydisanto2", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Jimmy De Santa");
            map[2013139108u] = new NpcPedModelProfile(2013139108u, "ig_lestercrest_3", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Eksekutif Bisnis", "Lester Crest");
            map[197443027u] = new NpcPedModelProfile(197443027u, "ig_vincent_2", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Vincent");
            map[1850188817u] = new NpcPedModelProfile(1850188817u, "ig_wendy", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos", "Wendy");
            map[3455013896u] = new NpcPedModelProfile(3455013896u, "mp_s_m_armoured_01", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Middle, "Pengawal Mobil Lapis Baja");
            map[2618542997u] = new NpcPedModelProfile(2618542997u, "mp_m_avongoon", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Jalanan");
            map[1264941816u] = new NpcPedModelProfile(1264941816u, "mp_f_cocaine_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Jalanan");
            map[1456705429u] = new NpcPedModelProfile(1456705429u, "mp_m_cocaine_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Jalanan");
            map[3079205365u] = new NpcPedModelProfile(3079205365u, "mp_f_counterfeit_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Jalanan");
            map[2555758964u] = new NpcPedModelProfile(2555758964u, "mp_m_counterfeit_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Jalanan");
            map[2014985464u] = new NpcPedModelProfile(2014985464u, "mp_f_forgery_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Jalanan");
            map[1631482011u] = new NpcPedModelProfile(1631482011u, "mp_m_forgery_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Jalanan");
            map[3534913217u] = new NpcPedModelProfile(3534913217u, "mp_f_meth_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Jalanan");
            map[3988008767u] = new NpcPedModelProfile(3988008767u, "mp_m_meth_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Jalanan");
            map[2992993187u] = new NpcPedModelProfile(2992993187u, "mp_f_weed_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Jalanan");
            map[2441008217u] = new NpcPedModelProfile(2441008217u, "mp_m_weed_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Jalanan");
            map[848542158u] = new NpcPedModelProfile(848542158u, "mp_f_boatstaff_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Pekerja Harian");
            map[3361671816u] = new NpcPedModelProfile(3361671816u, "mp_m_boatstaff_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Pekerja Harian");
            map[1297520375u] = new NpcPedModelProfile(1297520375u, "mp_m_bogdangoon", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Jalanan");
            map[3287737221u] = new NpcPedModelProfile(3287737221u, "mp_f_chbar_01", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Middle, "Bartender");
            map[3237179831u] = new NpcPedModelProfile(3237179831u, "mp_m_claude_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[1943971979u] = new NpcPedModelProfile(1943971979u, "mp_f_deadhooker", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Middle, "Pekerja Malam");
            map[1161072059u] = new NpcPedModelProfile(1161072059u, "mp_m_exarmy_01", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Middle, "Tentara / Marinir");
            map[1126998116u] = new NpcPedModelProfile(1126998116u, "mp_f_execpa_01", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Asisten Eksekutif");
            map[1500695792u] = new NpcPedModelProfile(1500695792u, "mp_f_execpa_02", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Asisten Eksekutif");
            map[1048844220u] = new NpcPedModelProfile(1048844220u, "mp_m_execpa_01", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Asisten Eksekutif");
            map[866411749u] = new NpcPedModelProfile(866411749u, "mp_m_famdd_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Families");
            map[1558115333u] = new NpcPedModelProfile(1558115333u, "mp_m_fibsec_01", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Agen Federal");
            map[431423238u] = new NpcPedModelProfile(431423238u, "mp_f_helistaff_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Pekerja Harian");
            map[943915367u] = new NpcPedModelProfile(943915367u, "mp_m_marston_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[3509125021u] = new NpcPedModelProfile(3509125021u, "mp_f_misty_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[4007317449u] = new NpcPedModelProfile(4007317449u, "mp_m_niko_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[606876839u] = new NpcPedModelProfile(606876839u, "mp_f_cardesign_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Mekanik Bengkel");
            map[1822283721u] = new NpcPedModelProfile(1822283721u, "mp_g_m_pros_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Jalanan");
            map[3660355662u] = new NpcPedModelProfile(3660355662u, "mp_m_securoguard_01", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Middle, "Pengawal Elit");
            map[416176080u] = new NpcPedModelProfile(416176080u, "mp_m_shopkeep_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Pegawai Toko");
            map[695248020u] = new NpcPedModelProfile(695248020u, "mp_f_stripperlite", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Middle, "Penari Klub Malam");
            map[3299219389u] = new NpcPedModelProfile(3299219389u, "mp_m_g_vagfun_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Anggota Geng Vagos");
            map[4154933561u] = new NpcPedModelProfile(4154933561u, "mp_m_waremech_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Mekanik Bengkel");
            map[921328393u] = new NpcPedModelProfile(921328393u, "mp_m_weapexp_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Pekerja Harian");
            map[1099321454u] = new NpcPedModelProfile(1099321454u, "mp_m_weapwork_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Pekerja Harian");
            map[2139205821u] = new NpcPedModelProfile(2139205821u, "mp_f_bennymech_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Mekanik Bengkel");
            map[1567728751u] = new NpcPedModelProfile(1567728751u, "s_f_y_airhostess_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pramugari");
            map[373000027u] = new NpcPedModelProfile(373000027u, "s_f_m_fembarber", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Penata Rambut");
            map[2014052797u] = new NpcPedModelProfile(2014052797u, "s_f_y_bartender_01", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Young, "Bartender");
            map[1250841910u] = new NpcPedModelProfile(1250841910u, "s_f_y_baywatch_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Penjaga Pantai");
            map[3163733717u] = new NpcPedModelProfile(3163733717u, "s_f_y_casino_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pekerja Harian");
            map[368603149u] = new NpcPedModelProfile(368603149u, "s_f_y_cop_01", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Young, "Petugas Polisi LSPD");
            map[1777626099u] = new NpcPedModelProfile(1777626099u, "s_f_y_factory_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pekerja Harian");
            map[42647445u] = new NpcPedModelProfile(42647445u, "s_f_y_hooker_01", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Young, "Pekerja Malam");
            map[348382215u] = new NpcPedModelProfile(348382215u, "s_f_y_hooker_02", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Young, "Pekerja Malam");
            map[51789996u] = new NpcPedModelProfile(51789996u, "s_f_y_hooker_03", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Young, "Pekerja Malam");
            map[2874755766u] = new NpcPedModelProfile(2874755766u, "s_f_y_scrubs_01", NpcPedSocialGroup.EmergencyMedical, NpcAgeBracket.Young, "Perawat Rumah Sakit");
            map[3767780806u] = new NpcPedModelProfile(3767780806u, "s_f_m_maid_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Petugas Kebersihan");
            map[3579522037u] = new NpcPedModelProfile(3579522037u, "s_f_y_migrant_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pekerja Harian");
            map[587253782u] = new NpcPedModelProfile(587253782u, "s_f_y_movprem_01", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Selebriti Vinewood");
            map[2680682039u] = new NpcPedModelProfile(2680682039u, "s_f_y_ranger_01", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Young, "Penjaga Hutan (Ranger)");
            map[2923947184u] = new NpcPedModelProfile(2923947184u, "s_f_m_shop_high", NpcPedSocialGroup.Elite, NpcAgeBracket.Middle, "Staf Butik Mewah");
            map[2842568196u] = new NpcPedModelProfile(2842568196u, "s_f_y_shop_low", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pegawai Toko");
            map[1055701597u] = new NpcPedModelProfile(1055701597u, "s_f_y_shop_mid", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pegawai Toko");
            map[1096929346u] = new NpcPedModelProfile(1096929346u, "s_f_y_sheriff_01", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Young, "Deputi Sheriff");
            map[1381498905u] = new NpcPedModelProfile(1381498905u, "s_f_y_stripper_01", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Young, "Penari Klub Malam");
            map[1846523796u] = new NpcPedModelProfile(1846523796u, "s_f_y_stripper_02", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Young, "Penari Klub Malam");
            map[1544875514u] = new NpcPedModelProfile(1544875514u, "s_f_y_stripperlite", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Young, "Penari Klub Malam");
            map[824925120u] = new NpcPedModelProfile(824925120u, "s_f_m_sweatshop_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Pegawai Toko");
            map[2231547570u] = new NpcPedModelProfile(2231547570u, "s_f_y_sweatshop_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pegawai Toko");
            map[3240507723u] = new NpcPedModelProfile(3240507723u, "s_f_y_clubbar_01", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Young, "Bartender");
            map[1644266841u] = new NpcPedModelProfile(1644266841u, "s_m_y_airworker", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pekerja Harian");
            map[1684083350u] = new NpcPedModelProfile(1684083350u, "s_m_m_movalien_01", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "Anak Indie / Hipster");
            map[2651349821u] = new NpcPedModelProfile(2651349821u, "s_m_y_ammucity_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Penjaga Toko Senjata");
            map[233415434u] = new NpcPedModelProfile(233415434u, "s_m_m_ammucountry", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Penjaga Toko Senjata");
            map[2512875213u] = new NpcPedModelProfile(2512875213u, "s_m_m_armoured_01", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Middle, "Pengawal Mobil Lapis Baja");
            map[1669696074u] = new NpcPedModelProfile(1669696074u, "s_m_m_armoured_02", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Middle, "Pengawal Mobil Lapis Baja");
            map[1657546978u] = new NpcPedModelProfile(1657546978u, "s_m_y_armymech_01", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Young, "Tentara / Marinir");
            map[2988916046u] = new NpcPedModelProfile(2988916046u, "s_m_y_autopsy_01", NpcPedSocialGroup.EmergencyMedical, NpcAgeBracket.Young, "Teknisi Forensik");
            map[68070371u] = new NpcPedModelProfile(68070371u, "s_m_m_autoshop_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Mekanik Bengkel");
            map[4033578141u] = new NpcPedModelProfile(4033578141u, "s_m_m_autoshop_02", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Mekanik Bengkel");
            map[3852538118u] = new NpcPedModelProfile(3852538118u, "s_m_y_barman_01", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Young, "Bartender");
            map[436345731u] = new NpcPedModelProfile(436345731u, "s_m_m_cntrybar_01", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Middle, "Bartender");
            map[189425762u] = new NpcPedModelProfile(189425762u, "s_m_y_baywatch_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Penjaga Pantai");
            map[3019107892u] = new NpcPedModelProfile(3019107892u, "s_m_y_blackops_01", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Young, "Pasukan Khusus");
            map[2047212121u] = new NpcPedModelProfile(2047212121u, "s_m_y_blackops_02", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Young, "Pasukan Khusus");
            map[1349953339u] = new NpcPedModelProfile(1349953339u, "s_m_y_blackops_03", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Young, "Pasukan Khusus");
            map[2681481517u] = new NpcPedModelProfile(2681481517u, "s_m_m_bouncer_01", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Middle, "Penjaga Pintu Klub");
            map[3640249671u] = new NpcPedModelProfile(3640249671u, "s_m_y_busboy_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pelayan Restoran");
            map[2912874939u] = new NpcPedModelProfile(2912874939u, "s_m_o_busker_01", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Older, "Seniman Jalanan");
            map[337826907u] = new NpcPedModelProfile(337826907u, "s_m_y_casino_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pekerja Harian");
            map[261586155u] = new NpcPedModelProfile(261586155u, "s_m_y_chef_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Koki Dapur");
            map[788443093u] = new NpcPedModelProfile(788443093u, "s_m_m_chemsec_01", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Middle, "Petugas Keamanan");
            map[71929310u] = new NpcPedModelProfile(71929310u, "s_m_y_clown_01", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Young, "Anak Indie / Hipster");
            map[3621428889u] = new NpcPedModelProfile(3621428889u, "s_m_y_construct_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pekerja Konstruksi");
            map[3321821918u] = new NpcPedModelProfile(3321821918u, "s_m_y_construct_02", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pekerja Konstruksi");
            map[1581098148u] = new NpcPedModelProfile(1581098148u, "s_m_y_cop_01", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Young, "Petugas Polisi LSPD");
            map[3387290987u] = new NpcPedModelProfile(3387290987u, "s_m_m_ccrew_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Pekerja Harian");
            map[3835149295u] = new NpcPedModelProfile(3835149295u, "s_m_y_dealer_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Pengedar Jalanan");
            map[2606068340u] = new NpcPedModelProfile(2606068340u, "s_m_y_devinsec_01", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Young, "Petugas Keamanan");
            map[349680864u] = new NpcPedModelProfile(349680864u, "s_m_m_dockwork_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Pekerja Pelabuhan");
            map[2255894993u] = new NpcPedModelProfile(2255894993u, "s_m_y_dockwork_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pekerja Pelabuhan");
            map[3564307372u] = new NpcPedModelProfile(3564307372u, "s_m_m_doctor_01", NpcPedSocialGroup.EmergencyMedical, NpcAgeBracket.Middle, "Dokter");
            map[579932932u] = new NpcPedModelProfile(579932932u, "s_m_y_doorman_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Petugas Valet / Pintu");
            map[1976765073u] = new NpcPedModelProfile(1976765073u, "s_m_y_dwservice_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pekerja Harian");
            map[4119890438u] = new NpcPedModelProfile(4119890438u, "s_m_y_dwservice_02", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pekerja Harian");
            map[1097048408u] = new NpcPedModelProfile(1097048408u, "s_m_y_factory_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pekerja Harian");
            map[3988550982u] = new NpcPedModelProfile(3988550982u, "s_m_m_fiboffice_01", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Eksekutif Bisnis");
            map[653289389u] = new NpcPedModelProfile(653289389u, "s_m_m_fiboffice_02", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Eksekutif Bisnis");
            map[2072724299u] = new NpcPedModelProfile(2072724299u, "s_m_m_fibsec_01", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Agen Federal");
            map[3065114024u] = new NpcPedModelProfile(3065114024u, "s_m_y_fireman_01", NpcPedSocialGroup.EmergencyMedical, NpcAgeBracket.Young, "Pemadam Kebakaran");
            map[2841034142u] = new NpcPedModelProfile(2841034142u, "s_m_m_gaffer_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Pekerja Harian");
            map[4000686095u] = new NpcPedModelProfile(4000686095u, "s_m_y_garbage", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Petugas Kebersihan");
            map[1240094341u] = new NpcPedModelProfile(1240094341u, "s_m_m_gardener_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Petani / Tukang Taman");
            map[815693290u] = new NpcPedModelProfile(815693290u, "s_m_y_grip_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pekerja Harian");
            map[1099825042u] = new NpcPedModelProfile(1099825042u, "s_m_m_hairdress_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Penata Rambut");
            map[4049719826u] = new NpcPedModelProfile(4049719826u, "s_m_m_highsec_01", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Middle, "Pengawal Elit");
            map[691061163u] = new NpcPedModelProfile(691061163u, "s_m_m_highsec_02", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Middle, "Pengawal Elit");
            map[1939545845u] = new NpcPedModelProfile(1939545845u, "s_m_y_hwaycop_01", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Young, "Polisi Jalan Tol");
            map[1650288984u] = new NpcPedModelProfile(1650288984u, "s_m_m_ciasec_01", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Agen Federal");
            map[2842417644u] = new NpcPedModelProfile(2842417644u, "s_m_m_janitor", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Petugas Kebersihan");
            map[2659242702u] = new NpcPedModelProfile(2659242702u, "s_m_m_lathandy_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Pekerja Harian");
            map[3724572669u] = new NpcPedModelProfile(3724572669u, "s_m_m_lifeinvad_01", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Karyawan Tech Lifeinvader");
            map[3684436375u] = new NpcPedModelProfile(3684436375u, "s_m_m_linecook", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Koki Dapur");
            map[1985653476u] = new NpcPedModelProfile(1985653476u, "s_m_m_lsmetro_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Pekerja Harian");
            map[2124742566u] = new NpcPedModelProfile(2124742566u, "s_m_m_mariachi_01", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "Seniman Jalanan");
            map[4074414829u] = new NpcPedModelProfile(4074414829u, "s_m_m_marine_01", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Middle, "Tentara / Marinir");
            map[4028996995u] = new NpcPedModelProfile(4028996995u, "s_m_m_marine_02", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Middle, "Tentara / Marinir");
            map[1702441027u] = new NpcPedModelProfile(1702441027u, "s_m_y_marine_01", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Young, "Tentara / Marinir");
            map[1490458366u] = new NpcPedModelProfile(1490458366u, "s_m_y_marine_02", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Young, "Tentara / Marinir");
            map[1925237458u] = new NpcPedModelProfile(1925237458u, "s_m_y_marine_03", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Young, "Tentara / Marinir");
            map[1142162924u] = new NpcPedModelProfile(1142162924u, "s_m_y_xmech_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Mekanik Bengkel");
            map[3189832196u] = new NpcPedModelProfile(3189832196u, "s_m_y_xmech_02", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Mekanik Bengkel");
            map[3977045190u] = new NpcPedModelProfile(3977045190u, "s_m_m_migrant_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Pekerja Harian");
            map[1021093698u] = new NpcPedModelProfile(1021093698u, "s_m_y_mime", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Young, "Seniman Jalanan");
            map[3887273010u] = new NpcPedModelProfile(3887273010u, "s_m_m_movspace_01", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "Anak Indie / Hipster");
            map[3630066984u] = new NpcPedModelProfile(3630066984u, "s_m_m_movprem_01", NpcPedSocialGroup.Elite, NpcAgeBracket.Middle, "Selebriti Vinewood");
            map[3008586398u] = new NpcPedModelProfile(3008586398u, "s_m_m_paramedic_01", NpcPedSocialGroup.EmergencyMedical, NpcAgeBracket.Middle, "Paramedis EMS");
            map[1209091352u] = new NpcPedModelProfile(1209091352u, "s_m_y_pestcont_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pekerja Harian");
            map[3881519900u] = new NpcPedModelProfile(3881519900u, "s_m_m_pilot_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Pilot");
            map[2872052743u] = new NpcPedModelProfile(2872052743u, "s_m_y_pilot_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pilot");
            map[4131252449u] = new NpcPedModelProfile(4131252449u, "s_m_m_pilot_02", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Pilot");
            map[1650036788u] = new NpcPedModelProfile(1650036788u, "s_m_m_postal_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Sopir / Kurir Logistik");
            map[1936142927u] = new NpcPedModelProfile(1936142927u, "s_m_m_postal_02", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Sopir / Kurir Logistik");
            map[1456041926u] = new NpcPedModelProfile(1456041926u, "s_m_m_prisguard_01", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Sipir Penjara");
            map[2981862233u] = new NpcPedModelProfile(2981862233u, "s_m_y_prisoner_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Narapidana");
            map[1596003233u] = new NpcPedModelProfile(1596003233u, "s_m_y_prismuscl_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Narapidana");
            map[4017173934u] = new NpcPedModelProfile(4017173934u, "s_m_y_ranger_01", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Young, "Penjaga Hutan (Ranger)");
            map[3227390873u] = new NpcPedModelProfile(3227390873u, "s_m_y_robber_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Pencuri / Perampok");
            map[1846684678u] = new NpcPedModelProfile(1846684678u, "s_m_y_shop_mask", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pegawai Toko");
            map[1092080539u] = new NpcPedModelProfile(1092080539u, "s_m_m_scientist_01", NpcPedSocialGroup.EmergencyMedical, NpcAgeBracket.Middle, "Ilmuwan Lab");
            map[3613962792u] = new NpcPedModelProfile(3613962792u, "s_m_m_security_01", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Middle, "Petugas Keamanan");
            map[2974087609u] = new NpcPedModelProfile(2974087609u, "s_m_y_sheriff_01", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Young, "Deputi Sheriff");
            map[451459928u] = new NpcPedModelProfile(451459928u, "s_m_m_snowcop_01", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Petugas Polisi LSPD");
            map[2035992488u] = new NpcPedModelProfile(2035992488u, "s_m_m_strperf_01", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "Seniman Jalanan");
            map[469792763u] = new NpcPedModelProfile(469792763u, "s_m_m_strpreach_01", NpcPedSocialGroup.CultSpiritual, NpcAgeBracket.Middle, "Pengkhotbah Jalanan");
            map[3465614249u] = new NpcPedModelProfile(3465614249u, "s_m_m_strvend_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Pedagang Kaki Lima");
            map[2457805603u] = new NpcPedModelProfile(2457805603u, "s_m_y_strvend_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pedagang Kaki Lima");
            map[2374966032u] = new NpcPedModelProfile(2374966032u, "s_m_y_swat_01", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Young, "Personel SWAT");
            map[411102470u] = new NpcPedModelProfile(411102470u, "s_m_m_gentransport", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Sopir / Kurir Logistik");
            map[1498487404u] = new NpcPedModelProfile(1498487404u, "s_m_m_trucker_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Sopir / Kurir Logistik");
            map[2680389410u] = new NpcPedModelProfile(2680389410u, "s_m_m_ups_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Sopir / Kurir Logistik");
            map[3502104854u] = new NpcPedModelProfile(3502104854u, "s_m_m_ups_02", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Sopir / Kurir Logistik");
            map[3389018345u] = new NpcPedModelProfile(3389018345u, "s_m_y_uscg_01", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Young, "Penjaga Pantai (USCG)");
            map[999748158u] = new NpcPedModelProfile(999748158u, "s_m_y_valet_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Petugas Valet / Pintu");
            map[2907468364u] = new NpcPedModelProfile(2907468364u, "s_m_y_waiter_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pelayan Restoran");
            map[2719478597u] = new NpcPedModelProfile(2719478597u, "s_m_y_westsec_01", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Young, "Petugas Keamanan");
            map[1426951581u] = new NpcPedModelProfile(1426951581u, "s_m_y_winclean_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Petugas Kebersihan");
            map[1299424319u] = new NpcPedModelProfile(1299424319u, "s_m_y_clubbar_01", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Young, "Bartender");
            map[1221043248u] = new NpcPedModelProfile(1221043248u, "s_m_y_waretech_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pekerja Harian");
            map[518696223u] = new NpcPedModelProfile(518696223u, "s_m_m_highsec_03", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Middle, "Pengawal Elit");
            map[3200789669u] = new NpcPedModelProfile(3200789669u, "s_m_y_westsec_02", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Young, "Petugas Keamanan");
            map[4198014287u] = new NpcPedModelProfile(4198014287u, "u_f_y_bikerchic", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Young, "Anak Klub Motor");
            map[773063444u] = new NpcPedModelProfile(773063444u, "u_f_m_corpse_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[3138220789u] = new NpcPedModelProfile(3138220789u, "u_f_m_casinocash_01", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Staf Manajemen Kasino");
            map[338154536u] = new NpcPedModelProfile(338154536u, "u_f_m_casinoshop_01", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Staf Manajemen Kasino");
            map[223828550u] = new NpcPedModelProfile(223828550u, "u_f_m_debbie_01", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Asisten Eksekutif");
            map[1415150394u] = new NpcPedModelProfile(1415150394u, "u_f_o_carol", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Older, "Warga Los Santos");
            map[2630685688u] = new NpcPedModelProfile(2630685688u, "u_f_o_eileen", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Older, "Warga Los Santos");
            map[2503965067u] = new NpcPedModelProfile(2503965067u, "u_f_y_beth", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[967594628u] = new NpcPedModelProfile(967594628u, "u_f_y_lauren", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[450271392u] = new NpcPedModelProfile(450271392u, "u_f_y_taylor", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[2624589981u] = new NpcPedModelProfile(2624589981u, "u_f_y_corpse_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[228356856u] = new NpcPedModelProfile(228356856u, "u_f_y_corpse_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[2526768638u] = new NpcPedModelProfile(2526768638u, "u_f_y_hotposh_01", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Sosialita Rockford Hills");
            map[3064628686u] = new NpcPedModelProfile(3064628686u, "u_f_y_comjane", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[4040474158u] = new NpcPedModelProfile(4040474158u, "u_f_y_jewelass_01", NpcPedSocialGroup.Business, NpcAgeBracket.Young, "Staf Toko Perhiasan");
            map[1095737979u] = new NpcPedModelProfile(1095737979u, "u_f_m_miranda", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[1573528872u] = new NpcPedModelProfile(1573528872u, "u_f_y_mistress", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Young, "Sosialita Kehidupan Malam");
            map[894928436u] = new NpcPedModelProfile(894928436u, "u_f_o_moviestar", NpcPedSocialGroup.Elite, NpcAgeBracket.Older, "Selebriti Vinewood");
            map[602513566u] = new NpcPedModelProfile(602513566u, "u_f_y_poppymich", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Sosialita Rockford Hills");
            map[3538133636u] = new NpcPedModelProfile(3538133636u, "u_f_y_princess", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Sosialita Rockford Hills");
            map[3306347811u] = new NpcPedModelProfile(3306347811u, "u_f_o_prolhost_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Older, "Warga Los Santos");
            map[2718472679u] = new NpcPedModelProfile(2718472679u, "u_f_m_promourn_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[1535236204u] = new NpcPedModelProfile(1535236204u, "u_f_y_spyactress", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[3954904244u] = new NpcPedModelProfile(3954904244u, "u_f_m_miranda_02", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[1823868411u] = new NpcPedModelProfile(1823868411u, "u_f_y_poppymich_02", NpcPedSocialGroup.Elite, NpcAgeBracket.Young, "Sosialita Rockford Hills");
            map[222643882u] = new NpcPedModelProfile(222643882u, "u_f_y_danceburl_01", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Young, "Penari Panggung Klub");
            map[130590395u] = new NpcPedModelProfile(130590395u, "u_f_y_dancelthr_01", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Young, "Penari Panggung Klub");
            map[2900533745u] = new NpcPedModelProfile(2900533745u, "u_f_y_dancerave_01", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Young, "Penari Panggung Klub");
            map[4037813798u] = new NpcPedModelProfile(4037813798u, "u_m_y_abner", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[4042020578u] = new NpcPedModelProfile(4042020578u, "u_m_m_aldinapoli", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[3479321132u] = new NpcPedModelProfile(3479321132u, "u_m_y_antonb", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[2431602996u] = new NpcPedModelProfile(2431602996u, "u_m_y_juggernaut_01", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Young, "Petugas Keamanan");
            map[3658575486u] = new NpcPedModelProfile(3658575486u, "u_m_y_babyd", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[3272005365u] = new NpcPedModelProfile(3272005365u, "u_m_m_bankman", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Manajer Bank");
            map[1984382277u] = new NpcPedModelProfile(1984382277u, "u_m_m_bikehire_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Middle, "Pekerja Harian");
            map[2543361176u] = new NpcPedModelProfile(2543361176u, "u_m_m_blane", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[4161104501u] = new NpcPedModelProfile(4161104501u, "u_m_m_curtis", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[2526968950u] = new NpcPedModelProfile(2526968950u, "u_m_m_vince", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[4188740747u] = new NpcPedModelProfile(4188740747u, "u_m_o_dean", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Older, "Warga Los Santos");
            map[4150317356u] = new NpcPedModelProfile(4150317356u, "u_m_y_caleb", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[2145640135u] = new NpcPedModelProfile(2145640135u, "u_m_y_croupthief_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Pencuri / Perampok");
            map[1278330017u] = new NpcPedModelProfile(1278330017u, "u_m_y_gabriel", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[4218162071u] = new NpcPedModelProfile(4218162071u, "u_m_y_ushi", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[2340239206u] = new NpcPedModelProfile(2340239206u, "u_m_y_burgerdrug_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pegawai Toko");
            map[610290475u] = new NpcPedModelProfile(610290475u, "u_m_y_chip", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[755956971u] = new NpcPedModelProfile(755956971u, "u_m_y_cyclist_01", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Pesepeda");
            map[2495782975u] = new NpcPedModelProfile(2495782975u, "u_m_y_corpse_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[1646160893u] = new NpcPedModelProfile(1646160893u, "u_m_m_doa_01", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Middle, "Agen Federal");
            map[712602007u] = new NpcPedModelProfile(712602007u, "u_m_m_edtoh", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[1191548746u] = new NpcPedModelProfile(1191548746u, "u_m_y_militarybum", NpcPedSocialGroup.HomelessAddict, NpcAgeBracket.Young, "Veteran Tunawisma");
            map[874722259u] = new NpcPedModelProfile(874722259u, "u_m_m_fibarchitect", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[2243544680u] = new NpcPedModelProfile(2243544680u, "u_m_y_fibmugger_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Pencuri / Perampok");
            map[1189322339u] = new NpcPedModelProfile(1189322339u, "u_m_o_finguru_01", NpcPedSocialGroup.Business, NpcAgeBracket.Older, "Konsultan Finansial");
            map[1169888870u] = new NpcPedModelProfile(1169888870u, "u_m_m_glenstank_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[3293887675u] = new NpcPedModelProfile(3293887675u, "u_m_m_griff_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[3333724719u] = new NpcPedModelProfile(3333724719u, "u_m_y_guido_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[3005388626u] = new NpcPedModelProfile(3005388626u, "u_m_y_gunvend_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Anggota Geng Jalanan");
            map[3446096293u] = new NpcPedModelProfile(3446096293u, "u_m_y_smugmech_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Mekanik Bengkel");
            map[4030826507u] = new NpcPedModelProfile(4030826507u, "u_m_y_hippie_01", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Young, "Komunitas Hippie");
            map[1813637474u] = new NpcPedModelProfile(1813637474u, "u_m_m_streetart_01", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "Seniman Mural");
            map[880829941u] = new NpcPedModelProfile(880829941u, "u_m_y_imporage", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Young, "Anak Indie / Hipster");
            map[2585681490u] = new NpcPedModelProfile(2585681490u, "u_m_o_taphillbilly", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Older, "Warga Pinggiran Blaine County");
            map[3459037009u] = new NpcPedModelProfile(3459037009u, "u_m_m_jesus_01", NpcPedSocialGroup.CultSpiritual, NpcAgeBracket.Middle, "Figur Spiritual Jalanan");
            map[3872144604u] = new NpcPedModelProfile(3872144604u, "u_m_m_jewelthief", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Pencuri / Perampok");
            map[2899099062u] = new NpcPedModelProfile(2899099062u, "u_m_m_jewelsec_01", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Middle, "Petugas Keamanan");
            map[2109968527u] = new NpcPedModelProfile(2109968527u, "u_m_y_justin", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[1380197501u] = new NpcPedModelProfile(1380197501u, "u_m_y_baygor", NpcPedSocialGroup.CultSpiritual, NpcAgeBracket.Young, "Pengikut Sekte Epsilon");
            map[2423691919u] = new NpcPedModelProfile(2423691919u, "u_m_m_willyfist", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[3367706194u] = new NpcPedModelProfile(3367706194u, "u_m_y_mani", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[479578891u] = new NpcPedModelProfile(479578891u, "u_m_m_markfost", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[728636342u] = new NpcPedModelProfile(728636342u, "u_m_m_filmdirector", NpcPedSocialGroup.Business, NpcAgeBracket.Middle, "Sutradara / Produser Film");
            map[732742363u] = new NpcPedModelProfile(732742363u, "u_m_o_filmnoir", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Older, "Warga Los Santos");
            map[1346941736u] = new NpcPedModelProfile(1346941736u, "u_m_y_paparazzi", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Young, "Paparazzi");
            map[2180468199u] = new NpcPedModelProfile(2180468199u, "u_m_m_partytarget", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "Anak Pesta");
            map[921110016u] = new NpcPedModelProfile(921110016u, "u_m_y_party_01", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Young, "Anak Pesta");
            map[3696858125u] = new NpcPedModelProfile(3696858125u, "u_m_y_pogo_01", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Young, "Anak Indie / Hipster");
            map[2073775040u] = new NpcPedModelProfile(2073775040u, "u_m_y_prisoner_01", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Young, "Narapidana");
            map[2237544099u] = new NpcPedModelProfile(2237544099u, "u_m_y_proldriver_01", NpcPedSocialGroup.WorkingClass, NpcAgeBracket.Young, "Pekerja Harian");
            map[3465937675u] = new NpcPedModelProfile(3465937675u, "u_m_m_promourn_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Middle, "Warga Los Santos");
            map[1888624839u] = new NpcPedModelProfile(1888624839u, "u_m_m_prolsec_01", NpcPedSocialGroup.MilitarySecurity, NpcAgeBracket.Middle, "Petugas Keamanan");
            map[1011059922u] = new NpcPedModelProfile(1011059922u, "u_m_y_rsranger_01", NpcPedSocialGroup.LawEnforcement, NpcAgeBracket.Young, "Petugas Polisi LSPD");
            map[1624626906u] = new NpcPedModelProfile(1624626906u, "u_m_m_rivalpap", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "Paparazzi");
            map[1794381917u] = new NpcPedModelProfile(1794381917u, "u_m_y_sbike", NpcPedSocialGroup.BeachFitness, NpcAgeBracket.Young, "Pembalap Motor");
            map[2886641112u] = new NpcPedModelProfile(2886641112u, "u_m_m_spyactor", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Middle, "Anak Indie / Hipster");
            map[2442448387u] = new NpcPedModelProfile(2442448387u, "u_m_y_staggrm_01", NpcPedSocialGroup.StreetUrban, NpcAgeBracket.Young, "Warga Los Santos");
            map[2494442380u] = new NpcPedModelProfile(2494442380u, "u_m_y_tattoo_01", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Young, "Seniman Tato");
            map[1787764635u] = new NpcPedModelProfile(1787764635u, "u_m_o_tramp_01", NpcPedSocialGroup.HomelessAddict, NpcAgeBracket.Older, "Tunawisma");
            map[2890614022u] = new NpcPedModelProfile(2890614022u, "u_m_y_zombie_01", NpcPedSocialGroup.HipsterCreative, NpcAgeBracket.Young, "Anak Indie / Hipster");
            map[1443057394u] = new NpcPedModelProfile(1443057394u, "u_m_y_danceburl_01", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Young, "Penari Panggung Klub");
            map[4202382694u] = new NpcPedModelProfile(4202382694u, "u_m_y_dancelthr_01", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Young, "Penari Panggung Klub");
            map[2145639711u] = new NpcPedModelProfile(2145639711u, "u_m_y_dancerave_01", NpcPedSocialGroup.Nightlife, NpcAgeBracket.Young, "Penari Panggung Klub");
            map[994527967u] = new NpcPedModelProfile(994527967u, "hc_driver", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Sopir Pelarian");
            map[193469166u] = new NpcPedModelProfile(193469166u, "hc_gunman", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Penembak Bayaran");
            map[2579169528u] = new NpcPedModelProfile(2579169528u, "hc_hacker", NpcPedSocialGroup.GangCriminal, NpcAgeBracket.Middle, "Peretas (Hacker)");
            return map;
        }
    }
}
