namespace AlienRace
{
    using AlienRace.ExtendedGraphics;
    using HarmonyLib;
    using JetBrains.Annotations;
    using RimWorld;
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text.RegularExpressions;
    using System.Xml;
    using System.Xml.Schema;
    using UnityEngine;
    using Verse;
    using Verse.AI;
    using static RimWorld.FoodUtility;

    [DefOf]
    public static class AlienDefOf
    {
        // ReSharper disable InconsistentNaming
        // ReSharper disable UnassignedField.Global
        public static TraitDef HAR_Xenophobia;

        public static ThoughtDef HAR_XenophobiaVsAlien;

        public static ThingCategoryDef HAR_AlienCorpseCategory;

        [MayRequireIdeology]
        public static HistoryEventDef HAR_AteAlienMeat;

        [MayRequireIdeology]
        public static HistoryEventDef HAR_AteNonAlienFood;

        [MayRequireIdeology]
        public static HistoryEventDef HAR_ButcheredAlien;

        [MayRequireIdeology]
        public static HistoryEventDef HAR_AlienDating_Dating;

        [MayRequireIdeology]
        public static HistoryEventDef HAR_AlienDating_BeginRomance;

        [MayRequireIdeology]
        public static HistoryEventDef HAR_AlienDating_SharedBed;

        [MayRequireIdeology]
        public static HistoryEventDef HAR_Alien_SoldSlave;

        #region Vanilla

        public static TraitDef Cannibal;

        public static ThoughtDef AteHumanlikeMeatDirect;
        public static ThoughtDef AteHumanlikeMeatAsIngredient;
        public static ThoughtDef AteHumanlikeMeatDirectCannibal;
        public static ThoughtDef AteHumanlikeMeatAsIngredientCannibal;
        public static ThoughtDef ButcheredHumanlikeCorpse;
        public static ThoughtDef KnowButcheredHumanlikeCorpse;

        public static NeedDef Mood;

        #endregion
        // ReSharper restore UnassignedField.Global
        // ReSharper restore InconsistentNaming
    }

    public static class Utilities
    {
        public static bool IsGenderApplicable(this GenderPossibility possibility, Gender gender) =>
            possibility switch
            {
                GenderPossibility.Either => true,
                GenderPossibility.Male => gender   == Gender.Male,
                GenderPossibility.Female => gender == Gender.Female,
                _ => false
            };

        public static bool DifferentRace(ThingDef one, ThingDef two) =>
            one != two && one != null && two != null && one.race.Humanlike && two.race.Humanlike &&
            !(one is ThingDef_AlienRace oneAr && oneAr.alienRace.generalSettings.notXenophobistTowards.Contains(two)) &&
            !(two is ThingDef_AlienRace twoAr && twoAr.alienRace.generalSettings.immuneToXenophobia);

        public static bool DifferentRaceMeat(ThingDef ingesterRace, ThingDef meatDef) =>
            ingesterRace.race?.meatDef != meatDef &&
            DifferentRace(ingesterRace, meatDef?.ingestible?.sourceDef);

        public static PawnKindDef BasicPawnKindOfFaction(this FactionDef faction, PawnKindDef fallback = null)
        {
            if(faction == null)
                return fallback ?? PawnKindDefOf.Colonist;

            if (faction.basicMemberKind != null)
                return faction.basicMemberKind;

            List<PawnKindDef> allPawnKinds = [];
            if (faction.pawnGroupMakers != null)
                foreach (PawnGroupMaker pgm in faction.pawnGroupMakers)
                {
                    List<PawnGenOption> options = pgm.options;
                    foreach (PawnGenOption pgo in options)
                        if (pgo.kind.RaceProps.Humanlike)
                            allPawnKinds.Add(pgo.kind);
                }

            return allPawnKinds.Count == 0 ?
                       fallback ?? PawnKindDefOf.Colonist : 
                       allPawnKinds.RandomElement();
        }

        private static List<AlienPartGenerator.BodyAddon> universalBodyAddons;

        public static List<AlienPartGenerator.BodyAddon> UniversalBodyAddons
        {
            get
            {
                if (universalBodyAddons == null)
                {
                    universalBodyAddons = [.. DefDatabase<RaceSettings>.AllDefsListForReading.SelectMany(rs => rs.universalBodyAddons)];
                    universalBodyAddons.GeneBodyAddonPatcher();

                    foreach (AlienPartGenerator.BodyAddon bodyAddon in universalBodyAddons) 
                        bodyAddon.offsets.west ??= bodyAddon.offsets.east;

                    DefaultGraphicsLoader graphicsLoader = new();
                    graphicsLoader.LoadAllGraphics("Universal Addons", universalBodyAddons.Cast<AlienPartGenerator.ExtendedGraphicTop>().ToArray());
                }

                return universalBodyAddons;
            }
        }

        public static void SetInstanceVariablesFromChildNodesOf(XmlNode xmlRootNode, object wanter, HashSet<string> excludedFieldNames)
        {
            Traverse traverse = Traverse.Create(wanter);
            foreach (XmlNode xmlNode in xmlRootNode.ChildNodes)
                if (!excludedFieldNames.Contains(xmlNode.Name))
                    SetFieldFromXmlNode(traverse, xmlNode, wanter, xmlNode.Name);
        }

        public static void SetFieldFromXmlNode(Traverse traverse, XmlNode xmlNode, object wanter, string fieldName)
        {
            Traverse field = traverse.Field(fieldName);

            if (!field.FieldExists())
            {
                if(fieldName != "#text")
                    Log.Error($"field {fieldName} for {wanter} doesn't exist\n{xmlNode.OuterXml}\n{xmlNode.ParentNode?.OuterXml}\n\n{xmlNode.ParentNode?.ParentNode?.OuterXml}");
                return;
            }

            Type valueType = field.GetValueType();

            XmlAttribute xmlAttribute = xmlNode.Attributes!["Class"];
            if (xmlAttribute != null)
            {
                Type typeInAnyAssembly = GenTypes.GetTypeInAnyAssembly(xmlAttribute.Value, valueType.Namespace);
                valueType = typeInAnyAssembly ?? valueType;
            }
            
            //if(wanter is Condition)
            //    Log.Message($"xml: {fieldName} | {valueType} | {xmlNode.OuterXml}");
            
            SetFieldFromXmlNodeRaw(field: field, xmlNode: xmlNode, wanter: wanter, fieldName: fieldName, valueType: valueType);
        }

        public static void SetFieldFromXmlNodeRaw(Traverse field, XmlNode xmlNode, object wanter, string fieldName, Type valueType)
        {
            if (valueType.IsSubclassOf(typeof(Def)))
                DirectXmlCrossRefLoader.RegisterObjectWantsCrossRef(wanter, fieldName, xmlNode.FirstChild.Value ?? xmlNode.Value ?? xmlNode.InnerText);
            else
                field.SetValue(valueType.IsGenericType || !ParseHelper.HandlesType(valueType) ?
                                   DirectXmlToObject.GetObjectFromXmlMethod(valueType)(xmlNode, false) :
                                   ParseHelper.FromString(xmlNode.InnerXml.Trim(), valueType));
        }


        public static void GeneBodyAddonPatcher(this List<AlienPartGenerator.BodyAddon> universal)
        {
            List<AlienPartGenerator.BodyAddon>             geneAddons  = new();
            AlienPartGenerator partHandler = new();
            partHandler.GenericOffsets();

            foreach (GeneDef gene in (DefDatabase<GeneDef>.AllDefsListForReading))
            {
                if (!gene.HasModExtension<BodyAddonGene>())
                    continue;
                BodyAddonGene har = gene.GetModExtension<BodyAddonGene>();
                har.addon.conditions.Add(new ConditionGene() { gene = gene } );
                har.addon.defaultOffsets  = partHandler.offsetDefaults.Find(on => on.name == har.addon.defaultOffset).offsets;
                geneAddons.Add(har.addon);

                if (!har.addons.NullOrEmpty())
                {
                    foreach (AlienPartGenerator.BodyAddon addon in har.addons)
                    {
                        addon.defaultOffsets  = partHandler.offsetDefaults.Find(on => on.name == addon.defaultOffset).offsets;
                        addon.conditions.Add(new ConditionGene { gene = gene });
                    }

                    geneAddons.AddRange(har.addons);
                }
            }
            
            universal.AddRange(geneAddons);
        }

        public class BodyAddonGene : DefModExtension
        {
            //public bool useAutogeneratedAddon = true;
            public AlienPartGenerator.BodyAddon       addon;
            public List<AlienPartGenerator.BodyAddon> addons;
        }
    }

    [UsedImplicitly]
    public class ThinkNode_ConditionalIsMemberOfRace : ThinkNode_Conditional
    {
        public List<ThingDef> races;

        public override ThinkNode DeepCopy(bool resolve = true)
        {
            ThinkNode_ConditionalIsMemberOfRace obj = (ThinkNode_ConditionalIsMemberOfRace)base.DeepCopy(resolve);
            obj.races = new List<ThingDef>(this.races);
            return obj;
        }

        protected override bool Satisfied(Pawn pawn) =>
            this.races.Contains(pawn.def);
    }

    [AttributeUsage(AttributeTargets.Field)]
    public class LoadDefFromField : Attribute
    {
        public string defName;

        public LoadDefFromField(string defName) =>
            this.defName = defName;

        public Def GetDef(Type defType) =>
            GenDefDatabase.GetDef(defType, this.defName);
    }

    public class Graphic_Multi_RotationFromData : Graphic_Multi
    {
        public override bool ShouldDrawRotated =>
            this.data?.drawRotated ?? false;

        public bool? westFlipped;
        public override bool WestFlipped => this.westFlipped ?? base.WestFlipped;
    }

    [StaticConstructorOnStartup]
    public static class CachedData
    {
        [StaticConstructorOnStartup]
        public static class Textures
        {
            public static readonly Texture2D AlienIconInactive = ContentFinder<Texture2D>.Get("AlienRace/UI/AlienIconInactive");
            public static readonly Texture2D AlienIconActive   = ContentFinder<Texture2D>.Get("AlienRace/UI/AlienIconActive");
        }

        private static readonly Dictionary<RaceProperties, ThingDef> racePropsToRaceDict = new();

        public static ThingDef GetRaceFromRaceProps(RaceProperties props)
        {
            if (!racePropsToRaceDict.ContainsKey(props))
                racePropsToRaceDict.Add(props,
                                        new List<ThingDef>(DefDatabase<ThingDef>.AllDefsListForReading).Concat(new List<ThingDef_AlienRace>(DefDatabase<ThingDef_AlienRace>.AllDefsListForReading))
                                                                                                       .First(td => td.race == props));

            return racePropsToRaceDict[props];
        }

        private static readonly Dictionary<ApparelProperties, ThingDef> apparelPropsToApparelDict = new();

        public static ThingDef GetApparelFromApparelProps(ApparelProperties props)
        {
            if (!apparelPropsToApparelDict.ContainsKey(props))
                apparelPropsToApparelDict.Add(props, DefDatabase<ThingDef>.AllDefsListForReading.First(td => td.apparel == props));

            return apparelPropsToApparelDict[props];
        }

        public delegate void FromOutfitStandDel(Building_OutfitStand outfitStand);

        public static readonly FromOutfitStandDel outfitStandRecacheGraphics = AccessTools.MethodDelegate<FromOutfitStandDel>(AccessTools.Method(typeof(Building_OutfitStand), "RecacheGraphics"));

        public static readonly AccessTools.FieldRef<Graphic_Multi> outfitStandBodyGraphic =
            AccessTools.StaticFieldRefAccess<Graphic_Multi>(AccessTools.Field(typeof(Building_OutfitStand), "bodyGraphic"));

        public static readonly AccessTools.FieldRef<Graphic_Multi> outfitStandHeadGraphic =
            AccessTools.StaticFieldRefAccess<Graphic_Multi>(AccessTools.Field(typeof(Building_OutfitStand), "headGraphic"));

        public static readonly AccessTools.FieldRef<Vector2> outfitStandDrawSizeBody =
            AccessTools.StaticFieldRefAccess<Vector2>(AccessTools.Field(typeof(Building_OutfitStand), "bodyDrawSize"));

        public static readonly AccessTools.FieldRef<Vector2> outfitStandDrawSizeHead =
            AccessTools.StaticFieldRefAccess<Vector2>(AccessTools.Field(typeof(Building_OutfitStand), "headDrawSize"));

        public delegate bool BoolFromPawnKindDefDel(PawnKindDef kindDef);

        public static readonly BoolFromPawnKindDefDel canBeChild =
            AccessTools.MethodDelegate<BoolFromPawnKindDefDel>(AccessTools.Method(typeof(ScenarioUtility), "CanBeChild"));

        public static readonly AccessTools.FieldRef<List<ThingStuffPair>> allApparelPairs =
            AccessTools.StaticFieldRefAccess<List<ThingStuffPair>>(AccessTools.Field(typeof(PawnApparelGenerator), "allApparelPairs"));

        public static readonly AccessTools.FieldRef<List<ThingStuffPair>> allWeaponPairs =
            AccessTools.StaticFieldRefAccess<List<ThingStuffPair>>(AccessTools.Field(typeof(PawnWeaponGenerator), "allWeaponPairs"));

        public delegate void FromPawnAndPawnRequestRefDel(Pawn pawn, ref PawnGenerationRequest request);

        public static readonly FromPawnAndPawnRequestRefDel generatePawnsRelations =
            AccessTools.MethodDelegate<FromPawnAndPawnRequestRefDel>(AccessTools.Method(typeof(PawnGenerator), "GeneratePawnRelations"));

        public delegate void FoodUtilityAddThoughtsFromIdeo(HistoryEventDef eventDef, Pawn ingester, ThingDef foodDef, MeatSourceCategory meatSourceCategory);

        public static readonly FoodUtilityAddThoughtsFromIdeo foodUtilityAddThoughtsFromIdeo =
            AccessTools.MethodDelegate<FoodUtilityAddThoughtsFromIdeo>(AccessTools.Method(typeof(FoodUtility), "AddThoughtsFromIdeo"));

        public delegate void FoodUtilityAddIngestThought(Pawn ingester, ThoughtDef def, Precept fromPrecept, List<ThoughtFromIngesting> ingestThoughts, ThingDef foodDef, MeatSourceCategory meatSourceCategory);

        public static readonly FoodUtilityAddIngestThought foodUtilityAddIngestThought =
            AccessTools.MethodDelegate<FoodUtilityAddIngestThought>(AccessTools.Method(typeof(FoodUtility), "TryAddIngestThought"));

        public static readonly AccessTools.FieldRef<PawnTextureAtlas, Dictionary<Pawn, PawnTextureAtlasFrameSet>> pawnTextureAtlasFrameAssignments =
            AccessTools.FieldRefAccess<PawnTextureAtlas, Dictionary<Pawn, PawnTextureAtlasFrameSet>>("frameAssignments");

        public static readonly AccessTools.FieldRef<List<FoodUtility.ThoughtFromIngesting>> ingestThoughts =
            AccessTools.StaticFieldRefAccess<List<FoodUtility.ThoughtFromIngesting>>(AccessTools.Field(typeof(FoodUtility), "ingestThoughts"));

        public static readonly AccessTools.FieldRef<Pawn_StoryTracker, Color> hairColor =
            AccessTools.FieldRefAccess<Pawn_StoryTracker, Color>(AccessTools.Field(typeof(Pawn_StoryTracker), "hairColor"));

        public static readonly AccessTools.FieldRef<Pawn_AgeTracker, Pawn> ageTrackerPawn =
            AccessTools.FieldRefAccess<Pawn_AgeTracker, Pawn>(AccessTools.Field(typeof(Pawn_AgeTracker), "pawn"));

        private static List<HeadTypeDef> defaultHeadTypeDefs;

        public static List<HeadTypeDef> DefaultHeadTypeDefs
        {
            get => defaultHeadTypeDefs.NullOrEmpty() ?
                       DefaultHeadTypeDefs = DefDatabase<HeadTypeDef>.AllDefsListForReading.Where(hd => Regex.IsMatch(hd.defName, @"(?>Male|Female)_(?>Average|Narrow)(?>Normal|Wide|Pointy)")).ToList() :
                       defaultHeadTypeDefs;
            set => defaultHeadTypeDefs = value;
        }

        public delegate Graphic_Multi GraphicMultiFromGraphicRequest(GraphicRequest req);

        public static readonly GraphicMultiFromGraphicRequest getInnerGraphic =
            AccessTools.MethodDelegate<GraphicMultiFromGraphicRequest>(AccessTools.Method(typeof(GraphicDatabase), "GetInner", [typeof(GraphicRequest)], [typeof(Graphic_Multi)]));

        public delegate void FromPawnDel(Pawn pawn);

        public static readonly FromPawnDel generateStartingPossessions =
            AccessTools.MethodDelegate<FromPawnDel>(AccessTools.Method(typeof(StartingPawnUtility), "GeneratePossessions"));

        public static readonly AccessTools.FieldRef<Pawn_StoryTracker, Color?> skinColorBase =
            AccessTools.FieldRefAccess<Pawn_StoryTracker, Color?>(AccessTools.Field(typeof(Pawn_StoryTracker), "skinColorBase"));

        public static readonly Action<Dialog_StylingStation, Rect> drawTabs = AccessTools.MethodDelegate<Action<Dialog_StylingStation, Rect>>(AccessTools.Method(typeof(Dialog_StylingStation), "DrawTabs"));

        public static readonly AccessTools.FieldRef<Dialog_StylingStation, Pawn> stationPawn = AccessTools.FieldRefAccess<Dialog_StylingStation, Pawn>("pawn");

        public static readonly AccessTools.FieldRef<Dialog_StylingStation, Color> stationDesiredHairColor = AccessTools.FieldRefAccess<Dialog_StylingStation, Color>("desiredHairColor");

        public static readonly AccessTools.FieldRef<Dialog_StylingStation, Dialog_StylingStation.StylingTab> stationCurTab = AccessTools.FieldRefAccess<Dialog_StylingStation, Dialog_StylingStation.StylingTab>("curTab");

        public static readonly AccessTools.FieldRef<object, bool>        statPartAgeUseBiologicalYearsField = AccessTools.FieldRefAccess<bool>(typeof(StatPart_Age), "useBiologicalYears");
        public static readonly AccessTools.FieldRef<object, SimpleCurve> statPartAgeCurveField              = AccessTools.FieldRefAccess<SimpleCurve>(typeof(StatPart_Age), "curve");

        public delegate void RenderTreeAddChild(PawnRenderTree tree, PawnRenderNode child, PawnRenderNode parent);

        public static readonly RenderTreeAddChild renderTreeAddChild =
            AccessTools.MethodDelegate<RenderTreeAddChild>(AccessTools.Method(typeof(PawnRenderTree), "AddChild"));

        public static readonly AccessTools.FieldRef<XmlElement, IXmlSchemaInfo> xmlElementName = AccessTools.FieldRefAccess<IXmlSchemaInfo>(typeof(XmlElement), "_name");

        public delegate IXmlSchemaInfo XmlDocumentAddName(XmlDocument document, string prefix, string localName, string namespaceURI, IXmlSchemaInfo schemaInfo);

        public static readonly XmlDocumentAddName xmlDocumentAddName = AccessTools.MethodDelegate<XmlDocumentAddName>(AccessTools.Method(typeof(XmlDocument), "AddXmlName"));

        public static readonly AccessTools.FieldRef<Dictionary<Type, Func<XmlNode, object>>> listFromXmlMethods = 
            AccessTools.StaticFieldRefAccess<Dictionary<Type, Func<XmlNode, object>>>(AccessTools.Field(typeof(DirectXmlToObject), "listFromXmlMethods"));

        public static readonly AccessTools.FieldRef<PawnRenderTree, PawnDrawParms> oldDrawParms = AccessTools.FieldRefAccess<PawnDrawParms>(typeof(PawnRenderTree), "oldParms");

        public delegate bool IsBioUsableDelegate(PawnBio bio, BackstoryCategoryFilter categoryFilter, PawnKindDef kind, Gender gender, string requiredLastName);
        public static readonly IsBioUsableDelegate isBioUsable = AccessTools.MethodDelegate<IsBioUsableDelegate>(AccessTools.Method(typeof(PawnBioAndNameGenerator), "IsBioUseable"));

        public delegate float PawnBioToFloat(PawnBio bio);
        public static readonly PawnBioToFloat bioSelectionWeight = AccessTools.MethodDelegate<PawnBioToFloat>(AccessTools.Method(typeof(PawnBioAndNameGenerator), "BioSelectionWeight"));
    }
}