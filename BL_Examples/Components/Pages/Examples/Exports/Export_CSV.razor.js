export async function enregistrerSous(nomParDefaut, typeMime, extension, base64Data) {
    // Convertit le Base64 en Blob binaire
    const binaire = atob(base64Data);
    const octets = new Uint8Array(binaire.length);
    for (let i = 0; i < binaire.length; i++) {
        octets[i] = binaire.charCodeAt(i);
    }
    const blob = new Blob([octets], { type: typeMime });

    // Ouvre la fenêtre native "Enregistrer sous..." (Chrome / Edge)
    if (window.showSaveFilePicker) {
        try {
            const handle = await window.showSaveFilePicker({
                suggestedName: nomParDefaut,
                types: [{
                    description: "Fichier CSV",
                    accept: { [typeMime]: [extension] }
                }]
            });
            const writable = await handle.createWritable();
            await writable.write(blob);
            await writable.close();
            return "Enregistré avec succès !";
        } catch (err) {
            if (err.name === "AbortError") {
                return "Enregistrement annulé.";
            }
            throw err;
        }
    }

    // Repli automatique si le navigateur ne supporte pas showSaveFilePicker
    const url = URL.createObjectURL(blob);
    const a = document.createElement("a");
    a.href = url;
    a.download = nomParDefaut;
    a.click();
    URL.revokeObjectURL(url);
    return "Téléchargé dans votre dossier Téléchargements.";
}
