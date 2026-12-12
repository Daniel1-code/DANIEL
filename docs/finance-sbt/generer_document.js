// Génère "SBT-Tech_Specification_Calculs_Financiers.docx"
// Usage : node generer_document.js   (depuis ce dossier)
const fs = require("fs");
const path = require("path");
const {
  Document, Packer, Paragraph, TextRun, ImageRun, Table, TableRow, TableCell,
  AlignmentType, HeadingLevel, WidthType, ShadingType, BorderStyle, LevelFormat,
  PageBreak, Header, Footer, PageNumber, TableOfContents, VerticalAlign,
} = require("docx");

const HERE = __dirname;
const LOGO = fs.readFileSync(path.join(HERE, "logo-sbt-tech.jpg"));
const OUT = path.join(HERE, "SBT-Tech_Specification_Calculs_Financiers.docx");

// ---------- Couleurs (inspirées du logo : acier / anthracite) ----------
const C = {
  dark: "2B2F36", steel: "5B6573", light: "E9ECF0", lighter: "F5F6F8",
  green: "E3F1E6", red: "F6E3E3", blue: "E4ECF6", yellow: "FFF6DA",
};
const W = 9638; // largeur utile A4 avec marges 2 cm (DXA)

// ---------- Calcul de l'exemple fil rouge (le document est généré à partir de ces calculs) ----------
const r = (x) => Math.round(x);
const E = {};
E.ventes_march = 25000000; E.prestations = 1000000;
E.achats_locaux = 9000000;
E.fob = 4000000; E.fret = 600000; E.assurance = 100000;
E.caf = E.fob + E.fret + E.assurance;
E.taux_douane = 0.20; E.droits = r(E.caf * E.taux_douane);
E.taux_autres_taxes = 0.01; E.autres_taxes_douane = r(E.caf * E.taux_autres_taxes);
E.transit = 313000;
E.cout_import = E.caf + E.droits + E.autres_taxes_douane + E.transit;
E.taux_tva = 0.18;
E.base_tva_import = E.caf + E.droits + E.autres_taxes_douane;
E.tva_import = r(E.base_tva_import * E.taux_tva);
E.achats_march = E.achats_locaux + E.cout_import;
E.si = 3000000; E.sf = 4000000; E.var_stock = E.si - E.sf;
E.cmv = E.achats_march + E.var_stock;
E.ca = E.ventes_march + E.prestations;
E.marge_com = E.ventes_march - E.cmv;
E.autres_achats = 800000; E.transports = 400000;
E.loyer = 1200000; E.telecom = 150000; E.honoraires = 250000;
E.services_ext = E.loyer + E.telecom + E.honoraires;
E.impots_taxes = 200000; E.autres_charges = 100000;
E.va = E.marge_com + E.prestations - E.autres_achats - E.transports - E.services_ext - E.impots_taxes - E.autres_charges;
E.salaires = 3500000; E.charges_sociales = 600000; E.personnel = E.salaires + E.charges_sociales;
E.ebe = E.va - E.personnel;
E.dot_vehicule = r(12000000 / 5 / 12); E.dot_info = r(3600000 / 3 / 12);
E.dotations = E.dot_vehicule + E.dot_info;
E.rex = E.ebe - E.dotations;
E.produits_fin = 50000; E.interets = r(10000000 * 0.09 / 12);
E.rfin = E.produits_fin - E.interets;
E.rao = E.rex + E.rfin;
E.prix_cession = 500000; E.vnc = 300000; E.hao = E.prix_cession - E.vnc;
E.rai = E.rao + E.hao;
E.taux_is = 0.25; E.is_calc = r(Math.max(0, E.rai) * E.taux_is);
E.taux_imf = 0.005; E.imf = r(E.ca * E.taux_imf);
E.is = Math.max(E.is_calc, E.imf);
E.rn = E.rai - E.is;
E.caf_auto = E.rn + E.dotations - E.prix_cession + E.vnc;
E.tva_collectee = r(E.ca * E.taux_tva);
E.tva_ded_local = r(E.achats_locaux * E.taux_tva);
E.tva_ded_services = r((E.autres_achats + E.transports + E.services_ext) * E.taux_tva);
E.tva_deductible = E.tva_ded_local + E.tva_import + E.tva_ded_services;
E.tva_a_payer = E.tva_collectee - E.tva_deductible;
E.cv = E.cmv + E.transports;
E.mcv = E.ca - E.cv; E.taux_mcv = E.mcv / E.ca;
E.charges_totales = E.cmv + E.autres_achats + E.transports + E.services_ext + E.impots_taxes + E.autres_charges + E.personnel + E.dotations + E.interets;
E.cf = E.charges_totales - E.cv;
E.sr = r(E.cf / E.taux_mcv);
E.marge_securite = E.ca - E.sr;
E.point_mort_jours = E.sr / E.ca * 30;
E.creances = 5000000; E.dettes_fourn = 3000000; E.dettes_fisc = 2000000;
E.bfr = E.sf + E.creances - E.dettes_fourn - E.dettes_fisc;

// Contrôle de cohérence : résultat courant via le seuil de rentabilité
if (E.mcv - E.cf + E.produits_fin !== E.rao) throw new Error("Incohérence MCV/CF vs RAO");

// ---------- Formatage ----------
const n = (x) => {
  const s = Math.round(Math.abs(x)).toString().replace(/\B(?=(\d{3})+(?!\d))/g, " ");
  return (x < 0 ? "−" : "") + s;
};
const f = (x) => n(x) + " FCFA";
const pct = (x, d = 2) => (x * 100).toFixed(d).replace(".", ",") + " %";

// ---------- Aides de mise en page ----------
const border = { style: BorderStyle.SINGLE, size: 4, color: "B8BEC7" };
const borders = { top: border, bottom: border, left: border, right: border };

// Texte avec **gras** et `code`
function runs(text, base = {}) {
  const out = [];
  const re = /(\*\*[^*]+\*\*|`[^`]+`)/g;
  let last = 0, m;
  while ((m = re.exec(text))) {
    if (m.index > last) out.push(new TextRun({ text: text.slice(last, m.index), ...base }));
    const t = m[0];
    if (t.startsWith("**")) out.push(new TextRun({ text: t.slice(2, -2), bold: true, ...base }));
    else out.push(new TextRun({ text: t.slice(1, -1), font: "Consolas", color: "8A2B2B", ...base }));
    last = m.index + t.length;
  }
  if (last < text.length) out.push(new TextRun({ text: text.slice(last), ...base }));
  return out;
}
const P = (text, opts = {}) => new Paragraph({ children: runs(text, opts.run || {}), spacing: { after: 120, line: 276 }, alignment: opts.align, ...(opts.p || {}) });
const H1 = (t) => new Paragraph({ heading: HeadingLevel.HEADING_1, children: [new TextRun(t)], pageBreakBefore: true });
const H1nb = (t) => new Paragraph({ heading: HeadingLevel.HEADING_1, children: [new TextRun(t)] });
const H2 = (t) => new Paragraph({ heading: HeadingLevel.HEADING_2, children: [new TextRun(t)] });
const H3 = (t) => new Paragraph({ heading: HeadingLevel.HEADING_3, children: [new TextRun(t)] });
const B = (t, lvl = 0) => new Paragraph({ numbering: { reference: "bul", level: lvl }, children: runs(t), spacing: { after: 60 } });
const N = (t, ref = "num") => new Paragraph({ numbering: { reference: ref, level: 0 }, children: runs(t), spacing: { after: 60 } });

// Encadré (formule, exemple, attention, code)
function box(lines, kind = "formule") {
  const styles = {
    formule: { fill: C.blue, label: "FORMULE", mono: true },
    exemple: { fill: C.green, label: "EXEMPLE", mono: false },
    attention: { fill: C.yellow, label: "ATTENTION", mono: false },
    code: { fill: C.lighter, label: null, mono: true },
    info: { fill: C.light, label: "BON À SAVOIR", mono: false },
  }[kind];
  const children = [];
  if (styles.label) children.push(new Paragraph({ children: [new TextRun({ text: styles.label, bold: true, size: 16, color: C.steel })], spacing: { after: 60 } }));
  for (const l of lines) {
    children.push(new Paragraph({
      children: styles.mono ? [new TextRun({ text: l === "" ? " " : l, font: "Consolas", size: 18 })] : runs(l),
      spacing: { after: styles.mono ? 0 : 60 },
    }));
  }
  return new Table({
    width: { size: W, type: WidthType.DXA }, columnWidths: [W],
    rows: [new TableRow({ cantSplit: true, children: [new TableCell({
      width: { size: W, type: WidthType.DXA }, children,
      shading: { fill: styles.fill, type: ShadingType.CLEAR, color: "auto" },
      margins: { top: 120, bottom: 120, left: 180, right: 180 },
      borders: { top: border, bottom: border, right: border, left: { style: BorderStyle.SINGLE, size: 24, color: C.steel } },
    })] })],
  });
}
const space = () => new Paragraph({ children: [], spacing: { after: 60 } });

// Tableau générique : headers[], rows[][], widths[] (somme = W), options
function table(headers, rows, widths, opt = {}) {
  const sum = widths.reduce((a, b) => a + b, 0);
  if (sum !== W) widths = widths.map((w, i) => (i === widths.length - 1 ? w + (W - sum) : w));
  const cell = (txt, i, isHead, fill, bold) => new TableCell({
    width: { size: widths[i], type: WidthType.DXA }, borders,
    shading: { fill: isHead ? C.dark : fill || "FFFFFF", type: ShadingType.CLEAR, color: "auto" },
    margins: { top: 60, bottom: 60, left: 100, right: 100 }, verticalAlign: VerticalAlign.CENTER,
    children: String(txt).split("\n").map((line) => new Paragraph({
      alignment: (opt.right || []).includes(i) && !isHead ? AlignmentType.RIGHT : AlignmentType.LEFT,
      children: isHead ? [new TextRun({ text: line, bold: true, color: "FFFFFF", size: 18 })] : runs(line, { size: 18, bold: bold || undefined }),
    })),
  });
  const trs = [new TableRow({ tableHeader: true, children: headers.map((h, i) => cell(h, i, true)) })];
  rows.forEach((row, ri) => {
    const meta = (opt.rowStyle && opt.rowStyle(row, ri)) || {};
    const fill = meta.fill || (ri % 2 ? C.lighter : "FFFFFF");
    trs.push(new TableRow({ cantSplit: true, children: row.map((c, i) => cell(c, i, false, fill, meta.bold)) }));
  });
  return new Table({ width: { size: W, type: WidthType.DXA }, columnWidths: widths, rows: trs });
}

// Fiche formule standard
function fiche({ titre, def, formule, vars, exemple, attention }) {
  const out = [H2(titre), P(def), box(formule, "formule"), space()];
  if (vars) out.push(table(["Variable", "Signification", "Source dans l'app"], vars, [2600, 4200, 2838]), space());
  if (exemple) out.push(box(exemple, "exemple"), space());
  if (attention) out.push(box(attention, "attention"), space());
  return out;
}

// =====================================================================
//                               CONTENU
// =====================================================================
const content = [];

// ---------- PAGE DE GARDE ----------
content.push(
  new Paragraph({ spacing: { before: 600, after: 300 }, alignment: AlignmentType.CENTER,
    children: [new ImageRun({ type: "jpg", data: LOGO, transformation: { width: 420, height: Math.round(420 * 680 / 1070) } })] }),
  new Paragraph({ alignment: AlignmentType.CENTER, spacing: { after: 120 }, children: [new TextRun({ text: "SBT TECH", bold: true, size: 44, color: C.dark, font: "Arial" })] }),
  new Paragraph({ alignment: AlignmentType.CENTER, spacing: { after: 600 }, children: [new TextRun({ text: "Smart Business Technology Corporate", size: 26, color: C.steel, font: "Arial" })] }),
  new Paragraph({ alignment: AlignmentType.CENTER, spacing: { after: 160 }, border: { top: { style: BorderStyle.SINGLE, size: 12, color: C.steel, space: 12 } },
    children: [new TextRun({ text: "Cahier des formules financières et comptables", bold: true, size: 40, color: C.dark, font: "Arial" })] }),
  new Paragraph({ alignment: AlignmentType.CENTER, spacing: { after: 160 }, children: [new TextRun({ text: "Spécification fonctionnelle, tutoriel et schémas de configuration", size: 26, color: C.steel })] }),
  new Paragraph({ alignment: AlignmentType.CENTER, spacing: { after: 600 }, border: { bottom: { style: BorderStyle.SINGLE, size: 12, color: C.steel, space: 12 } },
    children: [new TextRun({ text: "Du chiffre d'affaires au bénéfice net : ventes, achats, importations, charges, stocks, TVA, impôts", italics: true, size: 22 })] }),
  table(["Élément", "Valeur"], [
    ["Destinataire", "Équipe informatique / développeur de l'application"],
    ["Version", "1.0"],
    ["Date", "12 décembre 2026"],
    ["Référentiel comptable", "SYSCOHADA révisé (OHADA), avec correspondances PCG France"],
    ["Devise des exemples", "FCFA (XOF / XAF) — la devise est un paramètre"],
    ["Statut", "Document de travail — à valider avec un expert-comptable avant mise en production"],
  ], [3000, 6638]),
);

// ---------- SOMMAIRE ----------
content.push(H1("Sommaire"),
  new TableOfContents("Sommaire", { hyperlink: true, headingStyleRange: "1-2" }),
  P("Astuce : dans Word, faites clic droit sur le sommaire → « Mettre à jour les champs » pour actualiser les numéros de page.", { run: { italics: true, size: 18, color: C.steel } }));

// ---------- 1. OBJET ----------
content.push(H1("1. Objet du document et comment l'utiliser"),
  P("Ce document décrit **toutes les règles de calcul** dont l'application a besoin pour transformer les opérations quotidiennes d'une entreprise (ventes, achats, importations, charges, salaires, stocks, emprunts…) en **chiffres financiers et comptables** compréhensibles : chiffre d'affaires, marges, valeur ajoutée, excédent brut d'exploitation, résultat, impôt, bénéfice net, TVA à payer, seuil de rentabilité, trésorerie."),
  P("L'objectif de l'application : permettre à un commerçant, un chef de PME ou un gestionnaire **qui n'est ni comptable ni financier** de saisir ses données simplement et d'obtenir automatiquement des résultats justes. Toute la complexité est portée par le moteur de calcul décrit ici."),
  H2("1.1 À qui s'adresse ce document"),
  table(["Lecteur", "Ce qu'il y trouve"], [
    ["Développeur / informaticien", "Les formules exactes, l'ordre de calcul, le modèle de données, la configuration JSON, le pseudo-code et les jeux de tests."],
    ["Chef de projet / dirigeant", "Le schéma global (chapitre 3) et le glossaire (chapitre 2) pour comprendre et valider ce que l'application calcule."],
    ["Comptable chargé de la validation", "Les correspondances avec les comptes SYSCOHADA / PCG (annexe A) et les règles de gestion (chapitre 9)."],
  ], [3000, 6638]),
  space(),
  H2("1.2 Conventions utilisées"),
  B("**HT** = hors taxes, **TTC** = toutes taxes comprises. **Tous les calculs de résultat se font en HT.** La TVA est traitée à part (chapitre 6)."),
  B("Les noms de variables sont écrits en `snake_case` (exemple : `chiffre_affaires`). Le développeur peut les reprendre tels quels dans le code et la base de données."),
  B("Les montants sont arrondis à l'unité pour le FCFA (0 décimale) et au centime pour les devises à décimales (EUR, USD). L'arrondi se fait **uniquement à l'affichage et sur les lignes de facture**, jamais au milieu d'un calcul de synthèse."),
  B("Un signe **+** ajoute, un signe **−** retranche. Un résultat négatif est une **perte**."),
  B("Les encadrés ont un code couleur :"),
  B("bleu = **FORMULE** à implémenter ;", 1),
  B("vert = **EXEMPLE** chiffré ;", 1),
  B("jaune = **ATTENTION**, piège ou cas particulier.", 1),
  space(),
  box([
    "Tous les taux fiscaux cités (TVA 18 %, IS 25 %, IMF 0,5 %, droits de douane 20 %…) sont des **exemples**. Ils varient selon le pays (Côte d'Ivoire, Sénégal, Cameroun, Gabon, Congo…) et changent avec les lois de finances. Dans l'application, ils doivent **toujours** être des paramètres modifiables (chapitre 8), jamais écrits « en dur » dans le code.",
  ], "attention"),
);

// ---------- 2. GLOSSAIRE ----------
content.push(H1("2. Glossaire : chaque terme expliqué simplement"),
  P("Ce glossaire peut être repris tel quel dans l'application (info-bulles « ? » à côté de chaque indicateur)."),
  table(["Terme", "Explication simple", "Variable"], [
    ["Chiffre d'affaires (CA)", "Tout ce que l'entreprise a facturé à ses clients sur la période, hors taxes : ventes de marchandises + ventes de produits fabriqués + prestations de services.", "`chiffre_affaires`"],
    ["Vente de marchandises", "Revente d'un produit acheté sans le transformer (commerce, boutique, import-export).", "`ventes_marchandises`"],
    ["Prestation de services", "Travail vendu sans produit physique : réparation, conseil, transport, installation, formation…", "`prestations_services`"],
    ["Production vendue", "Vente de biens que l'entreprise a elle-même fabriqués ou transformés.", "`production_vendue`"],
    ["Achats de marchandises", "Coût des produits achetés pour être revendus, frais d'achat compris (transport, douane…).", "`achats_marchandises`"],
    ["Prix FOB", "« Free On Board » : prix du produit chargé sur le bateau/avion au pays du fournisseur, sans le transport international.", "`valeur_fob`"],
    ["Valeur CAF (CIF)", "Coût + Assurance + Fret : prix FOB + transport international + assurance. Sert de base aux droits de douane.", "`valeur_caf`"],
    ["Droits de douane", "Taxe payée à l'entrée du produit dans le pays, en % de la valeur CAF. C'est un coût d'achat (non récupérable).", "`droits_douane`"],
    ["Coût de revient d'importation (landed cost)", "Ce que le produit importé coûte réellement une fois arrivé au magasin : CAF + droits + taxes douanières + transit + transport local.", "`cout_import`"],
    ["Stock initial / final", "Valeur (au prix d'achat) des marchandises en magasin au début / à la fin de la période.", "`stock_initial`, `stock_final`"],
    ["Variation de stock", "Stock initial − stock final. Si le stock augmente, la variation est négative (on a acheté plus que vendu).", "`variation_stock`"],
    ["Coût d'achat des marchandises vendues (CAMV)", "Ce qu'ont coûté les seules marchandises réellement vendues : achats + variation de stock.", "`cout_marchandises_vendues`"],
    ["Marge commerciale (marge brute)", "Ventes de marchandises − coût d'achat des marchandises vendues. C'est ce que rapporte l'activité de négoce.", "`marge_commerciale`"],
    ["Taux de marge", "Marge / coût d'achat. Répond à « de combien je majore mon prix d'achat ? ».", "`taux_marge`"],
    ["Taux de marque", "Marge / prix de vente HT. Répond à « quelle part du prix de vente est de la marge ? ».", "`taux_marque`"],
    ["Coefficient multiplicateur", "Prix de vente HT / coût d'achat HT. Exemple : 1,5 = je vends 1,5 fois le prix d'achat.", "`coefficient`"],
    ["Charges externes / consommations", "Ce que l'entreprise paie à des tiers pour fonctionner : loyer, électricité, eau, téléphone, internet, fournitures, transport, honoraires, entretien, assurances, publicité…", "`autres_achats`, `transports`, `services_exterieurs`"],
    ["Impôts et taxes", "Taxes liées à l'activité, hors impôt sur le bénéfice et hors TVA : patente / contribution des patentes, taxe foncière, vignettes…", "`impots_taxes`"],
    ["Valeur ajoutée (VA)", "La richesse créée par l'entreprise : ce qu'elle produit ou vend moins ce qu'elle consomme chez les autres.", "`valeur_ajoutee`"],
    ["Charges de personnel", "Salaires bruts + primes + charges sociales patronales (CNPS, CNSS, IPRES… selon le pays).", "`charges_personnel`"],
    ["EBE (Excédent Brut d'Exploitation)", "Ce que l'activité rapporte avant amortissements, intérêts et impôt. Mesure la rentabilité « pure » du métier.", "`ebe`"],
    ["Amortissement / dotation", "Répartition du prix d'un bien durable (véhicule, ordinateur, machine) sur sa durée d'utilisation. C'est une charge sans sortie d'argent.", "`dotations_amortissements`"],
    ["Valeur nette comptable (VNC)", "Prix d'achat d'un bien − amortissements déjà comptés.", "`vnc`"],
    ["Résultat d'exploitation", "EBE − amortissements et provisions + reprises. Résultat du métier une fois l'usure du matériel prise en compte.", "`resultat_exploitation`"],
    ["Résultat financier", "Produits financiers (intérêts reçus, gains de change) − charges financières (intérêts d'emprunt, agios, pertes de change).", "`resultat_financier`"],
    ["RAO (Résultat des Activités Ordinaires)", "Résultat d'exploitation + résultat financier. Appelé « résultat courant avant impôt » en France.", "`resultat_activites_ordinaires`"],
    ["HAO (Hors Activités Ordinaires)", "Opérations exceptionnelles : vente d'un vieux véhicule, pénalités, dons, sinistres… Appelé « résultat exceptionnel » en France.", "`resultat_hao`"],
    ["Résultat avant impôt", "RAO + résultat HAO.", "`resultat_avant_impot`"],
    ["IS / BIC (impôt sur le bénéfice)", "Impôt calculé sur le bénéfice fiscal. Souvent avec un minimum à payer même en cas de perte (IMF).", "`impot_benefice`"],
    ["IMF (Impôt Minimum Forfaitaire)", "Minimum d'impôt calculé sur le CA, dû même si l'entreprise ne fait pas de bénéfice (selon pays).", "`imf`"],
    ["Résultat net (bénéfice / perte)", "Ce qui reste vraiment à l'entreprise après toutes les charges et l'impôt.", "`resultat_net`"],
    ["CAF (Capacité d'Autofinancement)", "Argent généré par l'activité et disponible pour rembourser, investir ou distribuer. ≈ résultat net + amortissements.", "`capacite_autofinancement`"],
    ["TVA collectée", "TVA facturée aux clients. Elle n'appartient pas à l'entreprise : elle la reverse à l'État.", "`tva_collectee`"],
    ["TVA déductible", "TVA payée aux fournisseurs et à la douane, que l'entreprise récupère.", "`tva_deductible`"],
    ["TVA à payer / crédit de TVA", "TVA collectée − TVA déductible. Si négatif = crédit de TVA reportable.", "`tva_a_payer`"],
    ["Charges variables", "Charges qui augmentent avec les ventes (marchandises, commissions, transport sur ventes).", "`charges_variables`"],
    ["Charges fixes", "Charges payées quelle que soit l'activité (loyer, salaires fixes, abonnements, amortissements).", "`charges_fixes`"],
    ["Marge sur coût variable (MCV)", "CA − charges variables. Ce qui reste pour payer les charges fixes et dégager un bénéfice.", "`marge_cout_variable`"],
    ["Seuil de rentabilité", "CA minimum à réaliser pour ne faire ni perte ni bénéfice.", "`seuil_rentabilite`"],
    ["Point mort", "Date (ou nombre de jours) à laquelle le seuil de rentabilité est atteint.", "`point_mort_jours`"],
    ["BFR (Besoin en Fonds de Roulement)", "Argent bloqué dans le cycle d'activité : stocks + créances clients − dettes fournisseurs et fiscales.", "`bfr`"],
    ["Trésorerie", "Argent réellement disponible (caisse + banque + mobile money).", "`tresorerie`"],
  ], [2500, 5200, 1938]),
);

// ---------- 3. SCHÉMA GLOBAL ----------
content.push(H1("3. Schémas : vue d'ensemble de l'application"),
  H2("3.1 Architecture fonctionnelle (Entrées → Moteur → Sorties)"),
  P("Le schéma ci-dessous montre comment l'application doit être découpée. Chaque colonne correspond à une couche logicielle."),
  table(["① ENTRÉES (saisie utilisateur)", "② MOTEUR DE CALCUL", "③ SORTIES (tableaux de bord)"], [
    ["Ventes / factures clients", "Calcul HT / TVA / TTC par ligne", "Chiffre d'affaires par période, produit, client"],
    ["Achats locaux / factures fournisseurs", "Coût d'achat des marchandises", "Marge commerciale, taux de marge et de marque"],
    ["Importations (FOB, fret, assurance, douane, transit)", "Coût de revient d'import + répartition par article", "Prix de revient unitaire, prix de vente conseillé"],
    ["Inventaires de stock", "Variation de stock, CAMV", "Valeur du stock, rotation"],
    ["Charges (loyer, électricité, transport…)", "Classement par nature (catégories)", "Valeur ajoutée, structure des charges"],
    ["Salaires et charges sociales", "Charges de personnel", "EBE"],
    ["Immobilisations (véhicules, matériel)", "Plan d'amortissement, VNC, plus-values", "Résultat d'exploitation, HAO"],
    ["Emprunts, frais bancaires", "Tableau d'emprunt, intérêts", "Résultat financier, RAO"],
    ["Paramètres (pays, taux, devise)", "Impôt sur le bénéfice, IMF, TVA nette", "Résultat net, TVA à payer, CAF, seuil de rentabilité, BFR"],
  ], [3212, 3213, 3213]),
  space(),
  H2("3.2 La cascade du chiffre d'affaires au bénéfice net"),
  P("C'est **le schéma central** de l'application. Chaque ligne se calcule à partir de la précédente. Les chiffres de droite sont ceux de l'exemple fil rouge (chapitre 7)."),
  table(["Étape", "Opération", "Indicateur obtenu", "Exemple"], [
    ["1", "Ventes de marchandises", "", f(E.ventes_march)],
    ["2", "− Coût d'achat des marchandises vendues", "", f(-E.cmv)],
    ["3", "= Marge commerciale", "MARGE COMMERCIALE", f(E.marge_com)],
    ["4", "+ Prestations de services / production vendue", "", f(E.prestations)],
    ["5", "− Autres achats, transports, services extérieurs", "", f(-(E.autres_achats + E.transports + E.services_ext))],
    ["6", "− Impôts et taxes, autres charges", "", f(-(E.impots_taxes + E.autres_charges))],
    ["7", "= Valeur ajoutée", "VALEUR AJOUTÉE", f(E.va)],
    ["8", "− Charges de personnel", "", f(-E.personnel)],
    ["9", "= Excédent brut d'exploitation", "EBE", f(E.ebe)],
    ["10", "− Dotations aux amortissements et provisions (+ reprises)", "", f(-E.dotations)],
    ["11", "= Résultat d'exploitation", "RÉSULTAT D'EXPLOITATION", f(E.rex)],
    ["12", "+ Produits financiers − charges financières", "", f(E.rfin)],
    ["13", "= Résultat des activités ordinaires", "RAO", f(E.rao)],
    ["14", "+ Produits HAO − charges HAO", "", f(E.hao)],
    ["15", "= Résultat avant impôt", "RÉSULTAT AVANT IMPÔT", f(E.rai)],
    ["16", "− Impôt sur le résultat (max(IS, IMF))", "", f(-E.is)],
    ["17", "= RÉSULTAT NET (bénéfice si > 0, perte si < 0)", "RÉSULTAT NET", f(E.rn)],
  ], [800, 4300, 2500, 2038], {
    right: [3],
    rowStyle: (row) => row[1].startsWith("=") ? { fill: row[2] === "RÉSULTAT NET" ? C.green : C.light, bold: true } : null,
  }),
  space(),
  P("Le **chiffre d'affaires total** affiché sur le tableau de bord est la somme des lignes 1 et 4 : " + f(E.ca) + "."),
  H2("3.3 Schéma du flux d'une importation"),
  table(["Étape", "Calcul", "Récupérable ?", "Va dans"], [
    ["Prix fournisseur (FOB)", "Facture × taux de change du jour", "—", "Coût d'achat"],
    ["+ Fret international", "Facture transporteur", "—", "Coût d'achat"],
    ["+ Assurance", "Facture assureur (ou % forfaitaire)", "—", "Coût d'achat"],
    ["= Valeur CAF", "FOB + fret + assurance", "—", "Base des droits"],
    ["+ Droits de douane", "CAF × taux tarifaire du produit", "Non", "Coût d'achat"],
    ["+ Autres taxes douanières (RS, PCS, PC…)", "CAF × taux", "Non", "Coût d'achat"],
    ["+ Transit, manutention, magasinage, transport local", "Factures transitaire", "Non (TVA sur leur facture : oui)", "Coût d'achat"],
    ["= Coût de revient d'importation HT", "Somme ci-dessus", "—", "Achats de marchandises"],
    ["TVA à l'importation", "(CAF + droits + taxes) × taux TVA", "Oui", "TVA déductible (PAS dans le coût)"],
  ], [2900, 3000, 1700, 2038]),
  space(),
  H2("3.4 Schéma de dépendance des calculs (ordre d'exécution)"),
  P("Le moteur doit calculer dans cet ordre. Une valeur ne peut être calculée que si celles dont elle dépend sont déjà connues."),
  table(["Ordre", "Indicateur", "Dépend de"], [
    ["1", "Lignes de vente HT, TVA, TTC", "Quantité, prix unitaire, remise, taux TVA"],
    ["2", "Coût de revient d'import", "FOB, fret, assurance, taux douane, transit, taux de change"],
    ["3", "Achats de marchandises", "Achats locaux HT + coûts d'import"],
    ["4", "Variation de stock", "Stock initial, stock final"],
    ["5", "Coût des marchandises vendues", "3, 4"],
    ["6", "Chiffre d'affaires", "1"],
    ["7", "Marge commerciale", "Ventes de marchandises (1), 5"],
    ["8", "Valeur ajoutée", "7, prestations, charges externes, impôts et taxes"],
    ["9", "Dotations aux amortissements", "Registre des immobilisations"],
    ["10", "EBE → Résultat d'exploitation", "8, charges de personnel, 9"],
    ["11", "Intérêts d'emprunt → Résultat financier", "Tableau d'emprunt, produits financiers"],
    ["12", "RAO, HAO, résultat avant impôt", "10, 11, cessions"],
    ["13", "Impôt (IS / IMF) → Résultat net", "12, 6, paramètres fiscaux"],
    ["14", "CAF, seuil de rentabilité, BFR, ratios", "Tout ce qui précède"],
    ["15", "TVA à payer", "TVA collectée (1), TVA déductible (achats, import, charges)"],
  ], [900, 3600, 5138]),
);

// ---------- 4. DONNÉES D'ENTRÉE ----------
content.push(H1("4. Les données à saisir (entrées)"),
  P("L'utilisateur ne doit **jamais** saisir un indicateur calculé (marge, VA, résultat…). Il saisit uniquement des opérations. Voici les formulaires minimaux."),
  H2("4.1 Vente (facture client)"),
  table(["Champ", "Type", "Obligatoire", "Remarque"], [
    ["date", "date", "Oui", "Détermine la période"],
    ["client", "référence", "Non", "Pour le CA par client et les créances"],
    ["type_vente", "liste : marchandise / production / service", "Oui", "Oriente vers la bonne ligne de la cascade"],
    ["article", "référence", "Si marchandise", "Permet la marge par produit"],
    ["quantite", "décimal", "Oui", "> 0"],
    ["prix_unitaire_ht", "montant", "Oui", "Ou TTC si l'utilisateur coche « prix TTC »"],
    ["remise_pct", "%", "Non", "0 par défaut"],
    ["taux_tva", "%", "Oui", "Pré-rempli depuis les paramètres ; 0 si exonéré"],
    ["statut_paiement", "payé / à crédit / partiel", "Oui", "Pour la trésorerie et les créances"],
  ], [2400, 2800, 1300, 3138]),
  space(),
  H2("4.2 Achat local (facture fournisseur)"),
  table(["Champ", "Type", "Remarque"], [
    ["date, fournisseur", "date, référence", ""],
    ["categorie", "liste (voir 4.4)", "Marchandise, matière première, ou charge"],
    ["article, quantite, prix_unitaire_ht", "", "Si marchandise : alimente le stock"],
    ["taux_tva, tva_recuperable", "%, oui/non", "Si non récupérable, la TVA s'ajoute au coût"],
    ["statut_paiement", "payé / à crédit", "Pour dettes fournisseurs"],
  ], [3400, 2600, 3638]),
  space(),
  H2("4.3 Dossier d'importation"),
  table(["Champ", "Type", "Remarque"], [
    ["devise, taux_change", "code ISO, décimal", "Ex. USD, 1 USD = 600 FCFA (taux à la date de dédouanement)"],
    ["lignes : article, quantite, prix_fob_devise", "", "Une ligne par article importé"],
    ["fret, assurance", "montant", "Si assurance inconnue : paramètre % forfaitaire du FOB"],
    ["taux_droits_douane", "% par article (code SH/tarif)", "Peut varier d'un article à l'autre"],
    ["autres_taxes_douane", "% ou montant", "Redevance statistique, prélèvements communautaires…"],
    ["frais_transit, manutention, transport_local", "montant HT", "Factures du transitaire"],
    ["tva_import", "montant", "Calculée, modifiable (valeur de la quittance douanière)"],
    ["cle_repartition", "valeur / poids / quantité", "Pour répartir les frais communs entre articles"],
  ], [3400, 2600, 3638]),
  space(),
  H2("4.4 Catégories de charges proposées à l'utilisateur"),
  P("L'utilisateur choisit un **libellé simple** ; l'application le range automatiquement dans le bon poste comptable. C'est ce qui permet à un non-comptable de produire un compte de résultat juste."),
  table(["Libellé affiché à l'utilisateur", "Poste de la cascade", "Compte SYSCOHADA", "Variable / Fixe"], [
    ["Marchandises pour revente", "Achats de marchandises", "601", "Variable"],
    ["Matières premières", "Achats de matières", "602", "Variable"],
    ["Eau, électricité, carburant, fournitures", "Autres achats", "604 / 605", "Fixe (paramétrable)"],
    ["Transport sur achats / ventes", "Transports", "61", "Variable"],
    ["Loyer", "Services extérieurs", "622", "Fixe"],
    ["Entretien, réparations", "Services extérieurs", "624", "Fixe"],
    ["Assurances", "Services extérieurs", "625", "Fixe"],
    ["Téléphone, internet", "Services extérieurs", "628", "Fixe"],
    ["Publicité, marketing", "Services extérieurs", "627", "Fixe"],
    ["Honoraires (comptable, avocat…)", "Services extérieurs", "632", "Fixe"],
    ["Frais bancaires (hors intérêts)", "Services extérieurs", "631", "Fixe"],
    ["Commissions sur ventes", "Services extérieurs", "632 / 633", "Variable"],
    ["Patente, taxes locales, vignettes", "Impôts et taxes", "64", "Fixe"],
    ["Pénalités, dons, divers", "Autres charges", "65", "Fixe"],
    ["Salaires, primes", "Charges de personnel", "661", "Fixe"],
    ["Cotisations sociales patronales", "Charges de personnel", "664", "Fixe"],
    ["Intérêts d'emprunt, agios", "Charges financières", "67", "Fixe"],
  ], [3500, 2500, 1600, 2038]),
);

// ---------- 5. FORMULES DÉTAILLÉES ----------
content.push(H1("5. Les formules détaillées, une par une"),
  P("Chaque fiche contient : une définition simple, la formule à coder, la liste des variables et un exemple chiffré."));

content.push(...fiche({
  titre: "5.1 Prix HT, TVA, TTC et remise (ligne de facture)",
  def: "Toute ligne de vente ou d'achat est d'abord calculée en HT. La TVA est ajoutée ensuite.",
  formule: [
    "montant_brut_ht = quantite × prix_unitaire_ht",
    "montant_remise  = montant_brut_ht × remise_pct",
    "montant_ht      = montant_brut_ht − montant_remise",
    "montant_tva     = arrondi(montant_ht × taux_tva)",
    "montant_ttc     = montant_ht + montant_tva",
    "",
    "Si l'utilisateur saisit un prix TTC :",
    "prix_unitaire_ht = prix_unitaire_ttc ÷ (1 + taux_tva)",
  ],
  exemple: [
    "10 sacs de ciment à 5 000 FCFA HT, remise 5 %, TVA 18 % :",
    "Brut HT = 10 × 5 000 = **50 000** ; remise = 2 500 ; HT = **47 500** ; TVA = 47 500 × 18 % = **8 550** ; TTC = **56 050 FCFA**.",
    "Prix saisi TTC 5 900 → HT = 5 900 ÷ 1,18 = **5 000 FCFA**.",
  ],
  attention: ["Arrondir la TVA **ligne par ligne** OU **au total de la facture**, mais choisir une seule méthode (paramètre `methode_arrondi_tva`) et s'y tenir partout, sinon les totaux ne tombent pas juste."],
}));

content.push(...fiche({
  titre: "5.2 Chiffre d'affaires (CA)",
  def: "Somme de toutes les ventes HT de la période, après remises, hors TVA. Les avoirs (retours clients) viennent en déduction.",
  formule: [
    "ventes_marchandises  = Σ montant_ht des ventes de type 'marchandise'",
    "production_vendue    = Σ montant_ht des ventes de type 'production'",
    "prestations_services = Σ montant_ht des ventes de type 'service'",
    "",
    "chiffre_affaires = ventes_marchandises + production_vendue",
    "                 + prestations_services − avoirs_clients_ht",
  ],
  vars: [
    ["montant_ht", "Montant HT de chaque ligne de facture, remise déduite", "Table `ventes_lignes`"],
    ["avoirs_clients_ht", "Retours, annulations, rabais accordés après facture", "Table `avoirs`"],
  ],
  exemple: [`Ventes de marchandises ${f(E.ventes_march)} + prestations ${f(E.prestations)} = CA **${f(E.ca)}**.`],
  attention: ["Le CA se comptabilise à la **date de facture**, pas à la date d'encaissement. Une vente à crédit compte dans le CA du mois de la facture. L'encaissement, lui, impacte la **trésorerie**."],
}));

content.push(...fiche({
  titre: "5.3 Coût de revient d'une importation",
  def: "Le coût réel d'un produit importé inclut tous les frais nécessaires pour l'amener jusqu'au magasin, sauf la TVA (récupérable).",
  formule: [
    "valeur_fob       = Σ (quantite × prix_fob_devise) × taux_change",
    "valeur_caf       = valeur_fob + fret + assurance",
    "droits_douane    = valeur_caf × taux_droits_douane",
    "autres_taxes     = valeur_caf × taux_autres_taxes",
    "cout_import_ht   = valeur_caf + droits_douane + autres_taxes",
    "                 + frais_transit + manutention + transport_local",
    "",
    "base_tva_import  = valeur_caf + droits_douane + autres_taxes",
    "tva_import       = base_tva_import × taux_tva          (→ TVA déductible)",
    "",
    "Répartition sur chaque article (clé = valeur FOB par défaut) :",
    "part_article     = fob_article ÷ valeur_fob",
    "cout_article     = fob_article + part_article × (cout_import_ht − valeur_fob)",
    "cout_unitaire    = cout_article ÷ quantite_article",
  ],
  exemple: [
    `FOB ${f(E.fob)} + fret ${f(E.fret)} + assurance ${f(E.assurance)} = CAF **${f(E.caf)}**.`,
    `Droits 20 % = ${f(E.droits)} ; autres taxes 1 % = ${f(E.autres_taxes_douane)} ; transit ${f(E.transit)}.`,
    `Coût de revient import HT = **${f(E.cout_import)}**.`,
    `TVA import = 18 % × ${f(E.base_tva_import)} = **${f(E.tva_import)}** (récupérable, hors coût).`,
    "Si le lot contient 1 000 téléphones : coût unitaire = " + f(E.cout_import / 1000) + ".",
  ],
  attention: [
    "Le taux de change à retenir est celui de la **date de dédouanement** (ou celui indiqué sur la déclaration en douane), pas celui du jour de la commande. Stocker le taux utilisé avec le dossier.",
    "Les **droits de douane** sont un coût. La **TVA import** n'est PAS un coût (elle est récupérée) si l'entreprise est assujettie à la TVA.",
  ],
}));

content.push(...fiche({
  titre: "5.4 Achats de marchandises",
  def: "Total des marchandises achetées sur la période (locales + importées), frais d'achat compris, net des remises et retours fournisseurs.",
  formule: [
    "achats_marchandises = Σ achats_locaux_ht (catégorie marchandise)",
    "                    + Σ cout_import_ht",
    "                    + frais_accessoires_achat",
    "                    − rabais_remises_ristournes_obtenus",
  ],
  exemple: [`Achats locaux ${f(E.achats_locaux)} + import ${f(E.cout_import)} = **${f(E.achats_march)}**.`],
}));

content.push(...fiche({
  titre: "5.5 Variation de stock et coût des marchandises vendues",
  def: "On ne vend pas forcément tout ce qu'on achète. Pour calculer une marge juste, on corrige les achats avec la variation du stock.",
  formule: [
    "variation_stock           = stock_initial − stock_final",
    "cout_marchandises_vendues = achats_marchandises + variation_stock",
    "",
    "Méthode alternative (gestion de stock article par article) :",
    "cout_marchandises_vendues = Σ (quantite_vendue × cout_unitaire_moyen_pondere)",
    "",
    "Coût moyen pondéré (CMUP) après chaque entrée :",
    "cmup = (stock_qte × cmup_ancien + qte_entree × cout_unitaire_entree)",
    "     ÷ (stock_qte + qte_entree)",
  ],
  vars: [
    ["stock_initial", "Valeur du stock au 1er jour de la période (= stock final de la période précédente)", "Inventaire / module stock"],
    ["stock_final", "Valeur du stock au dernier jour, au prix d'achat (jamais au prix de vente)", "Inventaire / module stock"],
  ],
  exemple: [
    `Stock initial ${f(E.si)}, stock final ${f(E.sf)} → variation = ${f(E.var_stock)} (le stock a augmenté).`,
    `Coût des marchandises vendues = ${f(E.achats_march)} ${E.var_stock < 0 ? "−" : "+"} ${f(Math.abs(E.var_stock))} = **${f(E.cmv)}**.`,
  ],
  attention: ["Sans inventaire de fin de période, l'application ne peut pas calculer une marge juste. Prévoir un rappel « Saisissez votre stock de fin de mois » ou un module de stock permanent (CMUP)."],
}));

content.push(...fiche({
  titre: "5.6 Marge commerciale, taux de marge, taux de marque, coefficient",
  def: "La marge commerciale mesure ce que rapporte l'activité d'achat-revente. Les taux permettent de comparer et de fixer les prix.",
  formule: [
    "marge_commerciale = ventes_marchandises − cout_marchandises_vendues",
    "taux_marge        = marge_commerciale ÷ cout_marchandises_vendues",
    "taux_marque       = marge_commerciale ÷ ventes_marchandises",
    "coefficient       = ventes_marchandises ÷ cout_marchandises_vendues",
    "",
    "Fixer un prix de vente à partir du coût :",
    "prix_vente_ht = cout_unitaire × (1 + taux_marge_souhaite)",
    "prix_vente_ht = cout_unitaire ÷ (1 − taux_marque_souhaite)",
  ],
  exemple: [
    `Marge = ${f(E.ventes_march)} − ${f(E.cmv)} = **${f(E.marge_com)}**.`,
    `Taux de marge = ${pct(E.marge_com / E.cmv)} ; taux de marque = ${pct(E.marge_com / E.ventes_march)} ; coefficient = ${(E.ventes_march / E.cmv).toFixed(4).replace(".", ",")}.`,
    "Article coûtant 10 000 FCFA, taux de marque visé 30 % → prix = 10 000 ÷ 0,70 = **14 286 FCFA HT**.",
  ],
  attention: ["Ne jamais confondre taux de marge et taux de marque : ils ne sont pas égaux. Afficher les deux avec une info-bulle."],
}));

content.push(...fiche({
  titre: "5.7 Valeur ajoutée (VA)",
  def: "Richesse créée par l'entreprise après avoir payé ce qu'elle consomme chez les autres (fournisseurs de services, énergie, loyers…).",
  formule: [
    "valeur_ajoutee = marge_commerciale",
    "               + production_vendue + prestations_services",
    "               + production_stockee + production_immobilisee",
    "               + produits_accessoires + subventions_exploitation",
    "               − achats_matieres_consommees  (achats + variation stock matières)",
    "               − autres_achats − transports − services_exterieurs",
    "               − impots_taxes − autres_charges",
  ],
  exemple: [
    `${f(E.marge_com)} + ${f(E.prestations)} − ${f(E.autres_achats)} − ${f(E.transports)} − ${f(E.services_ext)} − ${f(E.impots_taxes)} − ${f(E.autres_charges)}`,
    `= **${f(E.va)}**.`,
  ],
  attention: ["Les **subventions d'exploitation** sont rangées ici dans le SYSCOHADA (avant la VA). En PCG français, elles sont ajoutées après la VA, dans le calcul de l'EBE. Le choix se fait via le paramètre `referentiel`."],
}));

content.push(...fiche({
  titre: "5.8 Charges de personnel et EBE",
  def: "L'EBE mesure ce que l'activité rapporte avant toute considération d'investissement, de financement ou d'impôt.",
  formule: [
    "charges_personnel = salaires_bruts + primes + avantages",
    "                  + charges_sociales_patronales",
    "",
    "ebe = valeur_ajoutee − charges_personnel",
  ],
  exemple: [`Personnel = ${f(E.salaires)} + ${f(E.charges_sociales)} = ${f(E.personnel)} ; EBE = ${f(E.va)} − ${f(E.personnel)} = **${f(E.ebe)}**.`],
  attention: ["Ce sont les salaires **bruts** (avant retenues) + la part **patronale**. Les retenues salariales (impôt sur salaire, part salariale) ne sont pas une charge de plus : elles font partie du brut."],
}));

content.push(...fiche({
  titre: "5.9 Amortissements (dotations)",
  def: "Un véhicule ou un ordinateur sert plusieurs années. Son coût est réparti sur sa durée d'utilisation : c'est l'amortissement.",
  formule: [
    "Amortissement linéaire (méthode par défaut) :",
    "dotation_annuelle = (valeur_acquisition − valeur_residuelle) ÷ duree_annees",
    "dotation_periode  = dotation_annuelle × nb_jours_periode ÷ 360",
    "  (prorata temporis la 1re année, à partir de la date de mise en service)",
    "",
    "vnc = valeur_acquisition − Σ dotations_cumulees",
    "",
    "Amortissement dégressif (option) :",
    "taux_degressif = (1 ÷ duree) × coefficient (1,5 / 2 / 2,5 selon durée)",
    "dotation = vnc_debut_exercice × taux_degressif",
  ],
  vars: [
    ["valeur_acquisition", "Prix d'achat HT + frais d'installation/transport", "Registre `immobilisations`"],
    ["duree_annees", "Durée d'utilisation (paramètres par type de bien)", "Table `types_immobilisation`"],
  ],
  exemple: [
    `Véhicule 12 000 000 FCFA sur 5 ans → ${f(12000000 / 5)} / an → **${f(E.dot_vehicule)} / mois**.`,
    `Ordinateurs 3 600 000 FCFA sur 3 ans → **${f(E.dot_info)} / mois**. Total dotations du mois : **${f(E.dotations)}**.`,
  ],
}));
content.push(table(["Type de bien (durées indicatives)", "Durée", "Taux linéaire"], [
  ["Bâtiments commerciaux", "20 ans", "5 %"],
  ["Matériel et outillage", "5 à 10 ans", "10 à 20 %"],
  ["Matériel de transport", "4 à 5 ans", "20 à 25 %"],
  ["Matériel informatique", "3 ans", "33,33 %"],
  ["Mobilier de bureau", "10 ans", "10 %"],
  ["Logiciels", "2 à 3 ans", "33,33 à 50 %"],
], [4638, 2500, 2500]), space());

content.push(...fiche({
  titre: "5.10 Résultat d'exploitation",
  def: "Résultat du métier une fois l'usure du matériel et les risques (provisions) pris en compte.",
  formule: [
    "resultat_exploitation = ebe",
    "                      − dotations_amortissements − dotations_provisions",
    "                      + reprises_provisions + transferts_charges",
  ],
  exemple: [`${f(E.ebe)} − ${f(E.dotations)} = **${f(E.rex)}**.`],
}));

content.push(...fiche({
  titre: "5.11 Résultat financier",
  def: "Ce que coûte (ou rapporte) l'argent : intérêts payés sur les emprunts, intérêts reçus, gains et pertes de change.",
  formule: [
    "Intérêts d'un emprunt à remboursement constant (annuités constantes) :",
    "taux_periode = taux_annuel ÷ 12",
    "mensualite   = capital × taux_periode ÷ (1 − (1 + taux_periode)^(−nb_mois))",
    "interets_mois = capital_restant_du × taux_periode",
    "amortissement_capital = mensualite − interets_mois",
    "",
    "resultat_financier = produits_financiers + gains_change",
    "                   − interets_emprunts − agios − pertes_change",
  ],
  exemple: [
    `Capital restant dû 10 000 000 FCFA à 9 %/an : intérêts du mois = 10 000 000 × 0,09 ÷ 12 = **${f(E.interets)}**.`,
    `Résultat financier = ${f(E.produits_fin)} − ${f(E.interets)} = **${f(E.rfin)}**.`,
  ],
  attention: ["Seuls les **intérêts** sont une charge. Le remboursement du **capital** emprunté n'est PAS une charge : il diminue la trésorerie et la dette, mais pas le résultat. Erreur très fréquente."],
}));

content.push(...fiche({
  titre: "5.12 RAO, HAO et résultat avant impôt",
  def: "On sépare les opérations normales (RAO) des opérations exceptionnelles (HAO) pour que le dirigeant voie si son activité est rentable sans les « coups ».",
  formule: [
    "resultat_activites_ordinaires = resultat_exploitation + resultat_financier",
    "",
    "Cession d'une immobilisation :",
    "plus_ou_moins_value = prix_cession − vnc_au_jour_cession",
    "",
    "resultat_hao = produits_hao (prix de cession, dons reçus, …)",
    "             − charges_hao  (VNC des biens cédés, pénalités, sinistres, …)",
    "",
    "resultat_avant_impot = resultat_activites_ordinaires + resultat_hao",
  ],
  exemple: [
    `RAO = ${f(E.rex)} ${E.rfin < 0 ? "−" : "+"} ${f(Math.abs(E.rfin))} = **${f(E.rao)}**.`,
    `Vente d'un ancien matériel : prix ${f(E.prix_cession)}, VNC ${f(E.vnc)} → HAO = **${f(E.hao)}**.`,
    `Résultat avant impôt = **${f(E.rai)}**.`,
  ],
}));

content.push(...fiche({
  titre: "5.13 Impôt sur le bénéfice (IS) et minimum forfaitaire (IMF)",
  def: "L'impôt est calculé sur le bénéfice fiscal. Dans beaucoup de pays OHADA, il existe un minimum (IMF) calculé sur le CA, payable même en cas de perte.",
  formule: [
    "resultat_fiscal = resultat_avant_impot",
    "                + charges_non_deductibles − produits_non_imposables",
    "                − deficits_reportables",
    "",
    "is_theorique = max(0, resultat_fiscal) × taux_is",
    "imf          = max(imf_plancher, min(imf_plafond, chiffre_affaires × taux_imf))",
    "impot_benefice = max(is_theorique, imf)",
    "",
    "resultat_net = resultat_avant_impot − impot_benefice",
  ],
  exemple: [
    `IS = ${f(E.rai)} × 25 % = ${f(E.is_calc)} ; IMF = ${f(E.ca)} × 0,5 % = ${f(E.imf)} (plancher et plafond non appliqués dans cet exemple).`,
    `On retient le plus élevé : **${f(E.is)}**. Résultat net = ${f(E.rai)} − ${f(E.is)} = **${f(E.rn)}**.`,
  ],
  attention: [
    "L'impôt est **annuel**. Sur un tableau de bord mensuel, l'application affiche une **estimation** (« provision d'impôt ») calculée sur le résultat cumulé depuis le début de l'exercice, pas mois par mois indépendamment.",
    "Les petites entreprises sont souvent soumises à un régime simplifié / synthétique (impôt forfaitaire sur le CA). Prévoir le paramètre `regime_fiscal` : réel normal / réel simplifié / synthétique (forfait).",
  ],
}));

content.push(...fiche({
  titre: "5.14 Capacité d'autofinancement (CAF)",
  def: "Argent que l'activité a réellement généré, disponible pour rembourser les emprunts, investir ou rémunérer les associés.",
  formule: [
    "Méthode additive (à partir du résultat net) :",
    "caf = resultat_net",
    "    + dotations_amortissements_provisions − reprises",
    "    − prix_cession_immobilisations + vnc_immobilisations_cedees",
    "",
    "Contrôle (méthode soustractive) :",
    "caf = ebe + autres_produits_encaissables − autres_charges_decaissables",
    "    ± resultat_financier ± hao_encaissable − impot_benefice",
  ],
  exemple: [`${f(E.rn)} + ${f(E.dotations)} − ${f(E.prix_cession)} + ${f(E.vnc)} = **${f(E.caf_auto)}**.`],
}));

content.push(...fiche({
  titre: "5.15 TVA à payer",
  def: "L'entreprise collecte la TVA pour l'État sur ses ventes et récupère celle payée sur ses achats. Elle reverse la différence.",
  formule: [
    "tva_collectee  = Σ montant_tva des ventes − tva des avoirs clients",
    "tva_deductible = Σ tva achats locaux récupérables",
    "               + Σ tva_import + Σ tva sur charges et immobilisations",
    "tva_nette      = tva_collectee − tva_deductible − credit_tva_anterieur",
    "",
    "si tva_nette > 0 → tva_a_payer = tva_nette",
    "si tva_nette < 0 → credit_tva_a_reporter = −tva_nette",
  ],
  exemple: [
    `Collectée : ${f(E.ca)} × 18 % = ${f(E.tva_collectee)}.`,
    `Déductible : locale ${f(E.tva_ded_local)} + import ${f(E.tva_import)} + charges ${f(E.tva_ded_services)} = ${f(E.tva_deductible)}.`,
    `TVA à payer = **${f(E.tva_a_payer)}**.`,
  ],
  attention: ["La TVA n'apparaît **jamais** dans le compte de résultat (ni en produit ni en charge) sauf si elle est non récupérable : dans ce cas, elle s'ajoute au coût de l'achat."],
}));

content.push(...fiche({
  titre: "5.16 Seuil de rentabilité et point mort",
  def: "Répond à la question du dirigeant : « Combien dois-je vendre pour ne pas perdre d'argent ? »",
  formule: [
    "charges_variables   = Σ charges marquées 'variable' (cf. 4.4)",
    "charges_fixes       = total_charges_courantes − charges_variables",
    "marge_cout_variable = chiffre_affaires − charges_variables",
    "taux_mcv            = marge_cout_variable ÷ chiffre_affaires",
    "",
    "seuil_rentabilite   = charges_fixes ÷ taux_mcv",
    "marge_securite      = chiffre_affaires − seuil_rentabilite",
    "point_mort_jours    = seuil_rentabilite ÷ chiffre_affaires × nb_jours_periode",
  ],
  exemple: [
    `Charges variables = CMV ${f(E.cmv)} + transports ${f(E.transports)} = ${f(E.cv)}.`,
    `MCV = ${f(E.mcv)} ; taux MCV = ${pct(E.taux_mcv)} ; charges fixes = ${f(E.cf)}.`,
    `Seuil de rentabilité = **${f(E.sr)}** ; marge de sécurité = ${f(E.marge_securite)} ; point mort au **${Math.ceil(E.point_mort_jours)}e jour** du mois.`,
  ],
  attention: [`Contrôle automatique à coder : MCV − charges fixes + produits financiers doit être égal au RAO (${f(E.mcv)} − ${f(E.cf)} + ${f(E.produits_fin)} = ${f(E.rao)}).`],
}));

content.push(...fiche({
  titre: "5.17 BFR et trésorerie",
  def: "Le BFR mesure l'argent immobilisé dans les stocks et les crédits clients. Une entreprise rentable peut manquer de trésorerie si son BFR est élevé.",
  formule: [
    "bfr = stock_final + creances_clients + autres_creances",
    "    − dettes_fournisseurs − dettes_fiscales_sociales − autres_dettes",
    "",
    "tresorerie_fin = tresorerie_debut + encaissements − decaissements",
    "  encaissements = ventes TTC encaissées + emprunts reçus + apports + cessions",
    "  decaissements = achats TTC payés + charges payées + salaires nets",
    "                + cotisations + impôts + TVA versée + remboursement capital",
    "                + investissements",
    "",
    "delai_clients_jours      = creances_clients ÷ ca_ttc × 360",
    "delai_fournisseurs_jours = dettes_fournisseurs ÷ achats_ttc × 360",
    "rotation_stock_jours     = stock_moyen ÷ cout_marchandises_vendues × 360",
  ],
  exemple: [`BFR = ${f(E.sf)} + ${f(E.creances)} − ${f(E.dettes_fourn)} − ${f(E.dettes_fisc)} = **${f(E.bfr)}**.`],
}));

content.push(H2("5.18 Ratios clés à afficher sur le tableau de bord"),
  table(["Ratio", "Formule", "Exemple", "Lecture"], [
    ["Taux de marge commerciale", "marge_commerciale ÷ ventes_marchandises", pct(E.marge_com / E.ventes_march), "Part du prix de vente qui est de la marge"],
    ["Taux de valeur ajoutée", "valeur_ajoutee ÷ chiffre_affaires", pct(E.va / E.ca), "Richesse créée pour 100 de CA"],
    ["Taux d'EBE", "ebe ÷ chiffre_affaires", pct(E.ebe / E.ca), "Rentabilité du métier"],
    ["Poids des salaires", "charges_personnel ÷ valeur_ajoutee", pct(E.personnel / E.va), "Part de la VA versée au personnel"],
    ["Rentabilité nette", "resultat_net ÷ chiffre_affaires", pct(E.rn / E.ca), "Bénéfice pour 100 de CA"],
    ["Poids des intérêts", "interets ÷ ebe", pct(E.interets / E.ebe), "Alerte si > 30 %"],
    ["CAF / CA", "caf ÷ chiffre_affaires", pct(E.caf_auto / E.ca), "Capacité à s'autofinancer"],
    ["BFR en jours de CA", "bfr ÷ chiffre_affaires × 30", (E.bfr / E.ca * 30).toFixed(1).replace(".", ",") + " j", "Jours de ventes bloqués"],
  ], [2300, 3200, 1300, 2838], { right: [2] }),
);

// ---------- 6. TVA & taxes (points de vigilance) ----------
content.push(H1("6. TVA, taxes et cas particuliers"),
  table(["Situation", "Traitement dans l'application"], [
    ["Entreprise non assujettie à la TVA", "Paramètre `assujetti_tva = false` : aucune TVA collectée ; la TVA payée sur les achats s'ajoute au coût d'achat."],
    ["Produit exonéré (ex. produits de première nécessité)", "Taux 0 % sur l'article ; vente hors champ de la TVA collectée."],
    ["TVA non récupérable (ex. véhicule de tourisme, cadeaux)", "Case `tva_recuperable = false` : la TVA s'ajoute au coût de la charge ou de l'immobilisation."],
    ["Retenue à la source / précompte", "Montant retenu par le client : ne diminue pas le CA, c'est une créance sur l'État (acompte d'impôt)."],
    ["Taux de TVA réduit", "Table `taux_tva` avec plusieurs taux par pays ; taux choisi par article."],
    ["Vente à l'export", "TVA à 0 % (exonération à l'export), mais CA bien comptabilisé."],
    ["Achat en devise payé plus tard", "Écart de change entre la date de facture et la date de paiement → gain ou perte de change en résultat financier."],
    ["Avoir fournisseur / client", "Montant négatif qui réduit les achats / le CA et la TVA correspondante."],
    ["Acompte reçu d'un client", "N'est PAS du CA tant que la facture finale n'est pas émise ; c'est une dette envers le client."],
  ], [3600, 6038]),
);

// ---------- 7. EXEMPLE FIL ROUGE ----------
content.push(H1("7. Tutoriel : exemple complet pas à pas"),
  P("**Entreprise fictive : « Alpha Distribution »**, commerce de matériel électronique avec un petit atelier de réparation. Période : un mois (30 jours). Devise : FCFA. TVA 18 %, IS 25 %, IMF 0,5 % du CA."),
  H2("7.1 Étape 1 — Ce que l'utilisateur saisit"),
  table(["Donnée saisie", "Montant", "Catégorie choisie"], [
    ["Ventes de téléphones et accessoires (HT)", f(E.ventes_march), "Vente – marchandise"],
    ["Réparations facturées (HT)", f(E.prestations), "Vente – service"],
    ["Achats chez grossiste local (HT)", f(E.achats_locaux), "Marchandises pour revente"],
    ["Import Chine : FOB / fret / assurance", `${n(E.fob)} / ${n(E.fret)} / ${n(E.assurance)}`, "Dossier d'importation"],
    ["Droits de douane 20 % ; autres taxes 1 % ; transit", `taux ; taux ; ${f(E.transit)}`, "Dossier d'importation"],
    ["Stock en début / fin de mois", `${n(E.si)} / ${n(E.sf)}`, "Inventaire"],
    ["Électricité, eau, fournitures", f(E.autres_achats), "Eau, électricité, fournitures"],
    ["Livraisons clients", f(E.transports), "Transport sur ventes"],
    ["Loyer / téléphone-internet / comptable", `${n(E.loyer)} / ${n(E.telecom)} / ${n(E.honoraires)}`, "Loyer / Téléphone / Honoraires"],
    ["Patente (quote-part du mois)", f(E.impots_taxes), "Patente, taxes locales"],
    ["Divers (dons, petites pénalités)", f(E.autres_charges), "Pénalités, dons, divers"],
    ["Salaires bruts / charges patronales", `${n(E.salaires)} / ${n(E.charges_sociales)}`, "Salaires / Cotisations"],
    ["Véhicule 12 M (5 ans), ordinateurs 3,6 M (3 ans)", "—", "Immobilisations"],
    ["Emprunt : capital restant 10 M à 9 %", "—", "Emprunt"],
    ["Intérêts reçus sur compte épargne", f(E.produits_fin), "Produit financier"],
    ["Vente d'un ancien groupe électrogène (VNC 300 000)", f(E.prix_cession), "Cession d'immobilisation"],
  ], [4000, 2800, 2838]),
  space(),
  H2("7.2 Étape 2 — Calculs du moteur"),
  table(["N°", "Calcul", "Détail", "Résultat"], [
    ["a", "Valeur CAF", `${n(E.fob)} + ${n(E.fret)} + ${n(E.assurance)}`, f(E.caf)],
    ["b", "Coût de revient import", `${n(E.caf)} + ${n(E.droits)} + ${n(E.autres_taxes_douane)} + ${n(E.transit)}`, f(E.cout_import)],
    ["c", "Achats de marchandises", `${n(E.achats_locaux)} + ${n(E.cout_import)}`, f(E.achats_march)],
    ["d", "Variation de stock", `${n(E.si)} − ${n(E.sf)}`, f(E.var_stock)],
    ["e", "Coût des marchandises vendues", "c + d", f(E.cmv)],
    ["f", "Chiffre d'affaires", `${n(E.ventes_march)} + ${n(E.prestations)}`, f(E.ca)],
    ["g", "Marge commerciale", `${n(E.ventes_march)} − ${n(E.cmv)}`, f(E.marge_com)],
    ["h", "Valeur ajoutée", "g + services − charges externes − taxes − divers", f(E.va)],
    ["i", "EBE", `h − ${n(E.personnel)}`, f(E.ebe)],
    ["j", "Dotations", `${n(E.dot_vehicule)} + ${n(E.dot_info)}`, f(E.dotations)],
    ["k", "Résultat d'exploitation", "i − j", f(E.rex)],
    ["l", "Résultat financier", `${n(E.produits_fin)} − ${n(E.interets)}`, f(E.rfin)],
    ["m", "RAO", "k + l", f(E.rao)],
    ["n", "Résultat HAO", `${n(E.prix_cession)} − ${n(E.vnc)}`, f(E.hao)],
    ["o", "Résultat avant impôt", "m + n", f(E.rai)],
    ["p", "Impôt", `max(${n(E.is_calc)} ; ${n(E.imf)})`, f(E.is)],
    ["q", "RÉSULTAT NET", "o − p", f(E.rn)],
    ["r", "CAF", "q + j − cession + VNC", f(E.caf_auto)],
    ["s", "TVA à payer", `${n(E.tva_collectee)} − ${n(E.tva_deductible)}`, f(E.tva_a_payer)],
    ["t", "Seuil de rentabilité", `${n(E.cf)} ÷ ${pct(E.taux_mcv)}`, f(E.sr)],
    ["u", "BFR", "stock + créances − dettes", f(E.bfr)],
  ], [600, 2900, 3600, 2538], { right: [3], rowStyle: (row) => row[0] === "q" ? { fill: C.green, bold: true } : null }),
  space(),
  H2("7.3 Étape 3 — Ce que l'application affiche"),
  table(["Indicateur", "Valeur", "Message automatique proposé"], [
    ["Chiffre d'affaires", f(E.ca), "« Vous avez facturé " + f(E.ca) + " HT ce mois-ci. »"],
    ["Marge commerciale", f(E.marge_com) + " (" + pct(E.marge_com / E.ventes_march, 1) + ")", "« Sur 100 FCFA vendus, il vous reste " + Math.round(E.marge_com / E.ventes_march * 100) + " FCFA de marge. »"],
    ["EBE", f(E.ebe), "« Votre activité dégage " + f(E.ebe) + " avant amortissements et intérêts. »"],
    ["Bénéfice net", f(E.rn), E.rn >= 0 ? "« Bénéfice : votre entreprise gagne de l'argent. »" : "« Perte : vos charges dépassent vos produits. »"],
    ["Seuil de rentabilité", f(E.sr), "« Vous êtes rentable à partir du " + Math.ceil(E.point_mort_jours) + "e jour du mois. »"],
    ["TVA à reverser", f(E.tva_a_payer), "« Mettez de côté " + f(E.tva_a_payer) + " pour la déclaration de TVA. »"],
  ], [2400, 2800, 4438]),
);

// ---------- 8. CONFIGURATION ----------
content.push(H1("8. Configuration de l'application (schéma pour l'informaticien)"),
  H2("8.1 Fichier de paramètres (exemple JSON)"),
  P("Tous les taux et règles sont stockés dans une configuration modifiable par pays / par entreprise. Exemple :"),
  box([
    "{",
    '  "entreprise": { "nom": "Alpha Distribution", "pays": "CI",',
    '                  "devise": "XOF", "decimales": 0 },',
    '  "referentiel": "SYSCOHADA",            // ou "PCG_FR"',
    '  "exercice": { "debut": "2026-01-01", "fin": "2026-12-31" },',
    '  "fiscalite": {',
    '    "assujetti_tva": true,',
    '    "taux_tva": { "normal": 0.18, "reduit": 0.09, "exonere": 0 },',
    '    "methode_arrondi_tva": "par_ligne",   // ou "par_facture"',
    '    "regime_fiscal": "reel_normal",       // reel_simplifie, synthetique',
    '    "taux_is": 0.25,',
    '    "imf": { "taux": 0.005, "plancher": 3000000, "plafond": 35000000 },',
    '    "taux_charges_sociales_patronales": 0.1625',
    "  },",
    '  "douane": { "assurance_forfait_pct_fob": 0.005,',
    '              "autres_taxes_pct_caf": 0.01,',
    '              "cle_repartition_frais": "valeur" },',
    '  "stock": { "methode_valorisation": "CMUP" },  // ou "FIFO"',
    '  "amortissement": { "methode": "lineaire", "base_jours": 360 },',
    '  "alertes": { "poids_interets_ebe_max": 0.30,',
    '               "tresorerie_min": 1000000 }',
    "}",
  ], "code"),
  space(),
  box(["Les valeurs `plancher`, `plafond` et `taux_charges_sociales_patronales` ci-dessus sont des **exemples de format**. Elles doivent être renseignées selon la législation du pays par un comptable lors du paramétrage."], "attention"),
  space(),
  H2("8.2 Définition des formules en configuration (moteur déclaratif)"),
  P("Recommandation : décrire la cascade sous forme de **données** et non en dur dans le code. On peut ainsi ajouter un indicateur ou passer du SYSCOHADA au PCG sans redéployer."),
  box([
    '"indicateurs": [',
    '  { "code": "chiffre_affaires",',
    '    "formule": "ventes_marchandises + production_vendue',
    '                + prestations_services - avoirs_clients_ht" },',
    '  { "code": "cout_marchandises_vendues",',
    '    "formule": "achats_marchandises + (stock_initial - stock_final)" },',
    '  { "code": "marge_commerciale",',
    '    "formule": "ventes_marchandises - cout_marchandises_vendues" },',
    '  { "code": "valeur_ajoutee",',
    '    "formule": "marge_commerciale + production_vendue + prestations_services',
    '                - autres_achats - transports - services_exterieurs',
    '                - impots_taxes - autres_charges" },',
    '  { "code": "ebe", "formule": "valeur_ajoutee - charges_personnel" },',
    '  { "code": "resultat_exploitation",',
    '    "formule": "ebe - dotations_amortissements + reprises" },',
    '  { "code": "resultat_financier",',
    '    "formule": "produits_financiers - charges_financieres" },',
    '  { "code": "resultat_activites_ordinaires",',
    '    "formule": "resultat_exploitation + resultat_financier" },',
    '  { "code": "resultat_avant_impot",',
    '    "formule": "resultat_activites_ordinaires + produits_hao - charges_hao" },',
    '  { "code": "impot_benefice",',
    '    "formule": "MAX(MAX(0, resultat_avant_impot) * taux_is,',
    '                CLAMP(chiffre_affaires * imf.taux, imf.plancher, imf.plafond))" },',
    '  { "code": "resultat_net",',
    '    "formule": "resultat_avant_impot - impot_benefice" }',
    "]",
  ], "code"),
  space(),
  H2("8.3 Modèle de données minimal (tables)"),
  table(["Table", "Champs principaux", "Rôle"], [
    ["entreprises", "id, nom, pays, devise, referentiel, regime_fiscal", "Multi-société"],
    ["parametres", "entreprise_id, cle, valeur, date_effet", "Taux historisés (un taux change avec la loi de finances)"],
    ["clients / fournisseurs", "id, nom, pays, assujetti_tva", "Tiers"],
    ["articles", "id, libelle, type, taux_tva_id, cmup, stock_qte", "Produits et services"],
    ["ventes, ventes_lignes", "date, client_id, type_vente, qte, pu_ht, remise, tva, statut", "Chiffre d'affaires, TVA collectée"],
    ["achats, achats_lignes", "date, fournisseur_id, categorie_id, qte, pu_ht, tva, tva_recuperable", "Achats et charges"],
    ["imports, imports_lignes, imports_frais", "devise, taux_change, fob, fret, assurance, droits, taxes, transit, tva_import", "Coût de revient d'import"],
    ["categories_charges", "id, libelle_simple, poste_cascade, compte_syscohada, compte_pcg, variable", "Rangement automatique (cf. 4.4)"],
    ["mouvements_stock", "article_id, date, sens, qte, cout_unitaire", "Stock permanent / CMUP"],
    ["inventaires", "date, valeur_totale", "Stock initial / final"],
    ["immobilisations", "libelle, type, date_service, valeur, duree, methode, date_cession, prix_cession", "Amortissements, HAO"],
    ["emprunts, echeances", "capital, taux, duree, date_debut ; n°, interets, capital, restant_du", "Résultat financier, trésorerie"],
    ["salaires", "periode, employe, brut, charges_patronales, net", "Charges de personnel"],
    ["tresorerie_mouvements", "date, compte (caisse/banque/mobile money), montant, origine", "Trésorerie réelle"],
  ], [2700, 4300, 2638]),
  space(),
  H2("8.4 Pseudo-code du moteur de calcul"),
  box([
    "fonction calculer_compte_resultat(entreprise, date_debut, date_fin):",
    "    p = charger_parametres(entreprise, date_fin)",
    "",
    "    # 1. Agrégation des saisies (montants HT)",
    "    ventes   = somme_ventes_ht(date_debut, date_fin, groupe_par='type_vente')",
    "    achats   = somme_achats_ht(date_debut, date_fin, groupe_par='poste_cascade')",
    "    imports  = somme(cout_import_ht(d) pour d dans imports_dedouanes(periode))",
    "    stock_i  = valeur_stock(date_debut - 1 jour)",
    "    stock_f  = valeur_stock(date_fin)",
    "",
    "    # 2. Cascade (ordre imposé, cf. 3.4)",
    "    ca   = ventes.marchandise + ventes.production + ventes.service - avoirs",
    "    cmv  = achats.marchandises + imports + (stock_i - stock_f)",
    "    mc   = ventes.marchandise - cmv",
    "    va   = mc + ventes.production + ventes.service",
    "           - achats.autres_achats - achats.transports",
    "           - achats.services_exterieurs - achats.impots_taxes",
    "           - achats.autres_charges",
    "    ebe  = va - personnel(periode)",
    "    rex  = ebe - dotations(periode) + reprises(periode)",
    "    rfin = produits_financiers(periode) - interets(periode)",
    "    rao  = rex + rfin",
    "    hao  = produits_hao(periode) - charges_hao(periode)",
    "    rai  = rao + hao",
    "",
    "    # 3. Impôt : calculé sur le cumul de l'exercice puis proratisé",
    "    impot = estimer_impot(rai_cumule_exercice, ca_cumule_exercice, p)",
    "            - impot_deja_affecte_mois_precedents",
    "    rn   = rai - impot",
    "",
    "    # 4. Contrôles de cohérence",
    "    verifier(stock_f >= 0, 'Stock final négatif')",
    "    verifier(abs((ca - charges_variables) - charges_fixes",
    "                 + produits_fin - rao) < 1, 'Écart seuil/RAO')",
    "",
    "    retourner { ca, cmv, mc, va, ebe, rex, rfin, rao, hao, rai, impot, rn }",
  ], "code"),
);

// ---------- 9. RÈGLES DE GESTION ----------
content.push(H1("9. Règles de gestion et contrôles"),
  table(["N°", "Règle", "Comportement attendu"], [
    ["RG-01", "Calculs en HT", "Tous les indicateurs de résultat sont calculés sur des montants HT."],
    ["RG-02", "Précision", "Stocker les montants en entiers (plus petite unité : franc, centime) ou en type décimal. Jamais en nombre flottant (float/double)."],
    ["RG-03", "Arrondis", "Arrondi commercial (0,5 → supérieur) à l'affichage et sur les lignes de facture uniquement."],
    ["RG-04", "Période", "Une opération appartient à la période de sa date de facture (ventes/achats), de dédouanement (imports), de mise en service (amortissements)."],
    ["RG-05", "Période clôturée", "Une fois une période validée, ses saisies sont verrouillées ; une correction passe par un avoir ou une écriture de régularisation."],
    ["RG-06", "Historisation des taux", "Un calcul utilise le taux en vigueur à la date de l'opération (table `parametres` avec `date_effet`)."],
    ["RG-07", "Stock", "Le stock final d'une période devient automatiquement le stock initial de la suivante."],
    ["RG-08", "Remboursement d'emprunt", "Seuls les intérêts vont en charges ; le capital va en trésorerie / dettes."],
    ["RG-09", "Achat d'immobilisation", "Un bien durable au-delà d'un seuil (paramètre, ex. 500 000 FCFA) et utilisé > 1 an est immobilisé et amorti, pas passé en charge."],
    ["RG-10", "Résultat négatif", "Afficher « Perte » en rouge ; l'IS théorique vaut 0 mais l'IMF reste dû si applicable."],
    ["RG-11", "Devise", "Toute opération en devise est convertie dans la devise de l'entreprise au taux du jour de l'opération ; le taux est stocké."],
    ["RG-12", "Traçabilité", "Chaque indicateur affiché doit être cliquable pour voir le détail des opérations qui le composent."],
    ["RG-13", "Alertes", "Trésorerie < seuil ; marge en baisse > 10 % vs mois précédent ; intérêts > 30 % de l'EBE ; stock négatif."],
  ], [1000, 2600, 6038]),
);

// ---------- 10. JEUX DE TESTS ----------
content.push(H1("10. Jeux de tests pour valider le développement"),
  P("Le développeur doit automatiser ces cas (tests unitaires). Les valeurs attendues sont exactes."),
  table(["Test", "Entrées", "Résultat attendu"], [
    ["T01 – Ligne de facture", "qte 10, PU 5 000, remise 5 %, TVA 18 %", "HT 47 500 ; TVA 8 550 ; TTC 56 050"],
    ["T02 – Prix TTC → HT", "PU TTC 5 900, TVA 18 %", "PU HT 5 000"],
    ["T03 – CAF import", "FOB 4 000 000, fret 600 000, assur. 100 000", "CAF " + n(E.caf)],
    ["T04 – Coût import", "T03 + droits 20 %, taxes 1 %, transit 313 000", "Coût " + n(E.cout_import) + " ; TVA import " + n(E.tva_import)],
    ["T05 – CMV", "Achats " + n(E.achats_march) + ", SI " + n(E.si) + ", SF " + n(E.sf), "CMV " + n(E.cmv)],
    ["T06 – Marge", "Ventes march. " + n(E.ventes_march) + ", CMV " + n(E.cmv), "Marge " + n(E.marge_com) + " ; taux de marque " + pct(E.marge_com / E.ventes_march)],
    ["T07 – Cascade complète", "Données du chapitre 7", "VA " + n(E.va) + " ; EBE " + n(E.ebe) + " ; RN " + n(E.rn)],
    ["T08 – IMF supérieur à l'IS", "RAI 100 000, CA 50 000 000, IS 25 %, IMF 0,5 % (sans plancher)", "IS 25 000 < IMF 250 000 → impôt 250 000 ; RN −150 000"],
    ["T09 – Perte", "RAI −2 000 000, CA 10 000 000, IMF 0,5 % (sans plancher)", "IS 0 ; IMF 50 000 ; RN −2 050 000"],
    ["T10 – Amortissement prorata", "Bien 3 600 000, 3 ans, mis en service le 1er octobre", "Dotation année 1 = 3 600 000 ÷ 3 × 90 ÷ 360 = 300 000"],
    ["T11 – Crédit de TVA", "Collectée 500 000, déductible 800 000", "TVA à payer 0 ; crédit 300 000 reporté"],
    ["T12 – Remboursement d'emprunt", "Mensualité 300 000 dont intérêts 75 000", "Charge financière 75 000 uniquement"],
    ["T13 – Seuil de rentabilité", "CA " + n(E.ca) + ", CV " + n(E.cv) + ", CF " + n(E.cf), "SR " + n(E.sr)],
    ["T14 – Cession", "Prix 500 000, VNC 300 000", "HAO +200 000 ; CAF non impactée par la plus-value"],
  ], [2600, 3800, 3238]),
);

// ---------- ANNEXE A ----------
content.push(H1("Annexe A — Correspondance SYSCOHADA / PCG France"),
  table(["Poste de la cascade", "Comptes SYSCOHADA", "Comptes PCG France", "Sens"], [
    ["Ventes de marchandises", "701", "707", "Produit"],
    ["Production vendue", "702 à 705", "701 à 703", "Produit"],
    ["Prestations de services", "706", "706", "Produit"],
    ["Produits accessoires", "707", "708", "Produit"],
    ["Subventions d'exploitation", "71", "74", "Produit"],
    ["Achats de marchandises", "601", "607", "Charge"],
    ["Variation de stock de marchandises", "6031", "6037", "Charge (±)"],
    ["Achats de matières premières", "602", "601", "Charge"],
    ["Autres achats", "604, 605, 608", "602, 606", "Charge"],
    ["Transports", "61", "624", "Charge"],
    ["Services extérieurs", "62, 63", "61, 62", "Charge"],
    ["Impôts et taxes", "64", "63", "Charge"],
    ["Autres charges", "65", "65", "Charge"],
    ["Charges de personnel", "66", "64", "Charge"],
    ["Dotations aux amortissements et provisions", "681, 691", "681", "Charge"],
    ["Reprises de provisions", "791, 798", "781", "Produit"],
    ["Frais financiers", "67", "66", "Charge"],
    ["Produits financiers", "77", "76", "Produit"],
    ["Charges HAO / exceptionnelles", "81, 83, 85", "67", "Charge"],
    ["Produits HAO / exceptionnels", "82, 84, 86, 88", "77", "Produit"],
    ["Impôt sur le résultat", "89", "695", "Charge"],
    ["TVA collectée", "443", "44571", "Bilan (dette)"],
    ["TVA déductible", "445", "44566", "Bilan (créance)"],
  ], [3600, 2000, 2000, 2038]),
  space(),
  H2("Annexe B — Avertissement"),
  P("Ce document constitue une **spécification fonctionnelle** destinée au développement. Les formules suivent les principes du SYSCOHADA révisé et du Plan Comptable Général français. Les taux, seuils et régimes fiscaux varient selon les pays et évoluent chaque année : ils doivent être **paramétrés et validés par un expert-comptable** du pays d'exploitation avant toute mise en production. Les résultats produits par l'application sont des outils d'aide à la gestion et ne remplacent pas les états financiers officiels."),
  space(),
  new Paragraph({ alignment: AlignmentType.CENTER, spacing: { before: 400 },
    children: [new ImageRun({ type: "jpg", data: LOGO, transformation: { width: 160, height: Math.round(160 * 680 / 1070) } })] }),
  new Paragraph({ alignment: AlignmentType.CENTER, children: [new TextRun({ text: "SBT Tech — Smart Business Technology Corporate", bold: true, color: C.dark })] }),
);

// =====================================================================
const doc = new Document({
  creator: "SBT Tech", title: "Cahier des formules financières et comptables", description: "Spécification pour l'application de calculs financiers",
  styles: {
    default: { document: { run: { font: "Calibri", size: 22 } } },
    paragraphStyles: [
      { id: "Heading1", name: "Heading 1", basedOn: "Normal", next: "Normal", quickFormat: true,
        run: { font: "Arial", size: 32, bold: true, color: C.dark },
        paragraph: { spacing: { before: 240, after: 200 }, keepNext: true, outlineLevel: 0,
          border: { bottom: { style: BorderStyle.SINGLE, size: 8, color: C.steel, space: 4 } } } },
      { id: "Heading2", name: "Heading 2", basedOn: "Normal", next: "Normal", quickFormat: true,
        run: { font: "Arial", size: 26, bold: true, color: C.steel },
        paragraph: { spacing: { before: 280, after: 120 }, keepNext: true, outlineLevel: 1 } },
      { id: "Heading3", name: "Heading 3", basedOn: "Normal", next: "Normal", quickFormat: true,
        run: { font: "Arial", size: 22, bold: true, color: C.dark },
        paragraph: { spacing: { before: 200, after: 80 }, keepNext: true, outlineLevel: 2 } },
    ],
  },
  numbering: { config: [
    { reference: "bul", levels: [
      { level: 0, format: LevelFormat.BULLET, text: "•", alignment: AlignmentType.LEFT, style: { paragraph: { indent: { left: 540, hanging: 270 } } } },
      { level: 1, format: LevelFormat.BULLET, text: "–", alignment: AlignmentType.LEFT, style: { paragraph: { indent: { left: 1080, hanging: 270 } } } },
    ] },
    { reference: "num", levels: [{ level: 0, format: LevelFormat.DECIMAL, text: "%1.", alignment: AlignmentType.LEFT, style: { paragraph: { indent: { left: 540, hanging: 270 } } } }] },
  ] },
  features: { updateFields: true },
  sections: [{
    properties: { page: { size: { width: 11906, height: 16838 }, margin: { top: 1134, bottom: 1134, left: 1134, right: 1134, header: 500, footer: 500 } }, titlePage: true },
    headers: {
      default: new Header({ children: [new Paragraph({
        border: { bottom: { style: BorderStyle.SINGLE, size: 4, color: C.steel, space: 4 } },
        children: [
          new ImageRun({ type: "jpg", data: LOGO, transformation: { width: 50, height: 32 } }),
          new TextRun({ text: "   SBT Tech — Smart Business Technology Corporate", bold: true, size: 18, color: C.dark }),
          new TextRun({ text: "   |   Cahier des formules financières", size: 18, color: C.steel }),
        ] })] }),
      first: new Header({ children: [new Paragraph({ children: [] })] }),
    },
    footers: {
      default: new Footer({ children: [new Paragraph({ alignment: AlignmentType.CENTER, children: [
        new TextRun({ text: "SBT Tech — Document confidentiel — Page ", size: 16, color: C.steel }),
        new TextRun({ children: [PageNumber.CURRENT], size: 16, color: C.steel }),
        new TextRun({ text: " / ", size: 16, color: C.steel }),
        new TextRun({ children: [PageNumber.TOTAL_PAGES], size: 16, color: C.steel }),
      ] })] }),
      first: new Footer({ children: [new Paragraph({ children: [] })] }),
    },
    children: content,
  }],
});

Packer.toBuffer(doc).then((buf) => { fs.writeFileSync(OUT, buf); console.log("OK →", OUT); console.log(JSON.stringify(E, null, 0)); });
