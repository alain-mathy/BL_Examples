export async function enregistrerSous(nomParDefaut, typeMime, extension, base64Data) {
    const binaire = atob(base64Data);
    const octets = new Uint8Array(binaire.length);
    for (let i = 0; i < binaire.length; i++) {
        octets[i] = binaire.charCodeAt(i);
    }
    const blob = new Blob([octets], { type: typeMime });

    if (window.showSaveFilePicker) {
        try {
            const handle = await window.showSaveFilePicker({
                suggestedName: nomParDefaut,
                types: [{
                    description: "Document PDF",
                    accept: { [typeMime]: [extension] }
                }]
            });
            const writable = await handle.createWritable();
            await writable.write(blob);
            await writable.close();
            return "PDF enregistré avec succès !";
        } catch (err) {
            if (err.name === "AbortError") {
                return "Enregistrement annulé.";
            }
            throw err;
        }
    }

    const url = URL.createObjectURL(blob);
    const a = document.createElement("a");
    a.href = url;
    a.download = nomParDefaut;
    a.click();
    URL.revokeObjectURL(url);
    return "Téléchargé dans votre dossier Téléchargements.";
}
