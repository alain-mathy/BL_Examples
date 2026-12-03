export async function copierTexte(texte) {
    await navigator.clipboard.writeText(texte);
}
