"""Se sert de Tiron sur un Android branché ou simulé, comme le ferait quelqu'un.

    python outils/essai-android.py Tiron.apk dossier-des-captures dossier-des-sons [version-precedente.apk [ancienne.apk]]

ATTENTION : il efface les transcriptions de Tiron sur l'appareil. À lancer sur un simulateur.
Le dossier des sons contient « vocal.ogg », « recue.tiron » et « phrase.wav ». Le modèle de parole est pris pour de vrai : 700 Mo.
Demande « uiautomator2 » et « grpcio-tools » : l'outil d'Android refuse de lire un écran qui change sans cesse, ce que fait celui d'une écoute.
"""
import re
import subprocess
import sys
import time
import xml.etree.ElementTree as ET
from pathlib import Path

import uiautomator2

APPLI = "io.github.oceryon.tiron"
apk, captures, sons = sys.argv[1], Path(sys.argv[2]), Path(sys.argv[3])
precedente = sys.argv[4] if len(sys.argv) > 4 else None
# Cette même appli, compilée sous un numéro dépassé.
ancienne = sys.argv[5] if len(sys.argv) > 5 else None
captures.mkdir(parents=True, exist_ok=True)
MOT = "gateauxetverrespoursamedimatin"
lecteur = None


def adb(*arguments, binaire=False, refus=False):
    r = subprocess.run(["adb", *arguments], capture_output=True, timeout=180)
    if r.returncode and not refus:
        raise RuntimeError(f"adb {' '.join(arguments)} : {r.stderr.decode(errors='replace')}")
    return r.stdout if binaire else (r.stdout + (r.stderr if refus else b"")).decode("utf-8", errors="replace")


def ecran():
    """Tout ce qu'Android voit à l'écran : le texte de chaque élément, et où il est."""
    global lecteur
    for _ in range(3):
        try:
            lecteur = lecteur or uiautomator2.connect()
            elements = []
            for n in ET.fromstring(lecteur.dump_hierarchy()).iter("node"):
                x1, y1, x2, y2 = map(int, re.findall(r"-?\d+", n.get("bounds")))
                texte = (n.get("text") or n.get("content-desc") or "").replace("\xa0", " ").strip()
                if texte and x2 > x1 and y2 > y1:
                    elements.append((texte, (x1 + x2) // 2, (y1 + y2) // 2))
            return elements
        except (RuntimeError, ET.ParseError, uiautomator2.exceptions.BaseException, OSError) as e:
            print(f"Écran illisible : {e!r}"[:300], flush=True)
            lecteur = None
            time.sleep(1)
    return []


def attendre(*textes, delai=30):
    """Le premier de ces textes qui se montre."""
    fin = time.time() + delai
    while True:
        elements = ecran()
        for texte in textes:
            for exact in (True, False):
                for t, x, y in elements:
                    # Android 14 écrit ses propres boutons en capitales.
                    if t.lower() == texte.lower() or not exact and texte in t:
                        return x, y
        if time.time() > fin:
            raise AssertionError(f"« {' / '.join(textes)} » introuvable. À l'écran : {[e[0] for e in elements]}")
        time.sleep(1)


def toucher(*textes, delai=30):
    x, y = attendre(*textes, delai=delai)
    adb("shell", "input", "tap", str(x), str(y))
    time.sleep(1)


def absent(texte):
    assert not any(texte in t for t, _, _ in ecran()), f"« {texte} » devrait avoir disparu"


def capturer(nom):
    (captures / f"{nom}.png").write_bytes(adb("exec-out", "screencap", "-p", binaire=True))


def retour():
    adb("shell", "input", "keyevent", "BACK")
    time.sleep(1)


def activite():
    return adb("shell", "cmd", "package", "resolve-activity", "--brief", APPLI).split()[-1]


def lancer():
    adb("shell", "am", "start", "-W", "-n", activite())


def secondes():
    """Le compteur de l'écoute."""
    temps = [t for t, _, _ in ecran() if re.fullmatch(r"\d\d:\d\d", t)]
    assert temps, "le temps ne s'affiche pas"
    m, s = temps[-1].split(":")
    return int(m) * 60 + int(s)


def service():
    return adb("shell", "dumpsys", "activity", "services", f"{APPLI}/.Veille")


def ailleurs():
    """Attend qu'une fenêtre d'Android soit devant."""
    for _ in range(15):
        time.sleep(1)
        if APPLI not in adb("shell", "dumpsys", "window").split("mCurrentFocus")[1].splitlines()[0]:
            return
    raise AssertionError("le menu de partage ne s'est pas ouvert")


def dire(texte):
    print(texte, flush=True)


def media(nom):
    """L'adresse d'un fichier posé dans Téléchargements, telle qu'une autre appli la prêterait."""
    lignes = adb("shell", "content", "query", "--uri", "content://media/external/file", "--projection", "_id:_display_name")
    numero = next(re.search(r"_id=(\d+)", l).group(1) for l in lignes.splitlines() if nom in l)
    return f"content://media/external/file/{numero}"


def premiere_fois():
    # Le lanceur du téléphone simulé se fige, et sa fenêtre d'alerte couvre tout. Android ne relit ce réglage
    # qu'à un changement de configuration, d'où l'aller-retour en mode nuit.
    adb("shell", "settings", "put", "global", "hide_error_dialogs", "1")
    adb("shell", "cmd", "uimode", "night", "yes")
    time.sleep(5)
    adb("shell", "cmd", "uimode", "night", "no")
    time.sleep(2)
    capturer("0-telephone")  # Pour distinguer les défauts du téléphone simulé de ceux de Tiron.
    adb("install", "-r", apk)
    adb("logcat", "-c")
    lancer()
    attendre("Une seule chose avant de commencer", delai=90)
    capturer("1-premier-lancement")
    dire("L'appli s'ouvre et propose son modèle")
    toucher("Télécharger")
    time.sleep(4)
    assert "Veille" in service() and "isForeground=true" in service(), "rien ne garde le téléchargement en vie"
    adb("shell", "input", "keyevent", "HOME")
    time.sleep(8)
    lancer()
    attendre("Mo sur", "Pose le téléphone")
    capturer("2-telechargement")
    attendre("Pose le téléphone", delai=900)
    time.sleep(2)
    assert "isForeground=true" not in service(), "la notification reste après le téléchargement"
    dire("Le modèle se télécharge, même quand on regarde ailleurs, et ses empreintes sont bonnes")


def ecouter():
    global lecteur
    toucher("Écouter")
    attendre("While using the app")
    # Android ignore un appui donné pendant que sa question se montre encore.
    for accord in ("While using the app", "Allow"):
        for _ in range(5):
            time.sleep(1)
            if not any(t.lower() == accord.lower() for t, _, _ in ecran()):
                break
            toucher(accord)
    attendre("Terminer")
    attendre("J'écoute", "00:1", delai=60)
    # Android 14 écrit « types=00000080 », Android 16 « types=0x00000080 ».
    assert "isForeground=true" in service() and re.search(r"types=(0x)?0*80\b", service()), f"le micro n'est pas annoncé à Android : {service()[:1500]}"
    capturer("3-ecoute")
    avant, depuis = secondes(), time.time()
    adb("shell", "input", "keyevent", "SLEEP")
    debut = time.time()
    r = subprocess.run([sys.executable, "outils/parler-au-simulateur.py", str(sons / "phrase.wav")], capture_output=True, timeout=90)
    assert not r.returncode, f"la phrase n'est pas partie : {r.stderr.decode(errors='replace')[-1500:]}"
    time.sleep(max(4, 20 - (time.time() - debut)))
    adb("shell", "input", "keyevent", "WAKEUP")
    adb("shell", "wm", "dismiss-keyguard")
    time.sleep(2)
    assert "Personne ne regarde" in adb("logcat", "-d", "-s", "Tiron:I"), "écran éteint, Tiron ne se ménage pas"
    # Au réveil, Android 16 décrit parfois l'écran d'avant pendant plus de dix secondes, alors que l'image, elle, est juste.
    # On insiste, avec un lecteur neuf, et on compare au temps écoulé : une écoute arrêtée ne le rattraperait pas.
    for _ in range(15):
        ecart, passees = secondes() - avant, time.time() - depuis
        if ecart >= passees - 6:
            break
        lecteur = None
        time.sleep(2)
    else:
        raise AssertionError(f"écran éteint, l'écoute s'est arrêtée : {ecart} s en {passees:.0f} s")
    dire(f"Écran éteint vingt secondes : l'écoute a avancé de {ecart} s")
    capturer("3-ecoute-apres-la-phrase")
    if any("frique" in t for t, _, _ in ecran()):
        dire("La phrase dite au micro, écran éteint, est écrite")
    elif "pcm_readi failed" in adb("logcat", "-d"):
        # Vu sur l'image d'Android 16 : le micro du simulateur ne marche pas, avant même Tiron. Android 14 fait foi.
        dire("NON ESSAYÉ ICI : le micro de ce téléphone simulé est en panne")
    else:
        raise AssertionError(f"la phrase dite au micro ne s'est pas écrite : {[t for t, _, _ in ecran()]}")
    toucher("Pause")
    avant = secondes()
    time.sleep(4)
    assert secondes() == avant, "la pause n'arrête pas le temps"
    toucher("Reprendre")
    toucher("Marquer ce moment")
    attendre("Moment marqué")
    toucher("Notes")
    toucher("Ce que tu veux retenir", "Notes")
    # Un mot long, tapé d'une traite pendant que l'appli écrit : il y perdait des lettres.
    adb("shell", "input", "text", MOT)
    time.sleep(2)
    capturer("4-notes-clavier")
    retour()
    retour()
    adb("shell", "cmd", "statusbar", "expand-notifications")
    attendre("Tiron écoute")
    capturer("5-notification")
    adb("shell", "cmd", "statusbar", "collapse")
    time.sleep(1)
    toucher("Terminer")
    attendre("Réécouter", delai=60)
    attendre(MOT)
    capturer("6-relecture")
    time.sleep(1)
    assert "isForeground=true" not in service(), "la notification reste après l'écoute"
    dire("Pause, moment, notes, notification, fin : tout répond")
    retour()


def batterie():
    """Débranché : le texte provisoire s'arrête quand la batterie est basse, et « Écrire plus tard » attend la prise."""
    adb("shell", "dumpsys", "battery", "unplug")
    adb("shell", "dumpsys", "battery", "set", "level", "15")
    # L'interface d'Android 16 simulé plante parfois en annonçant la batterie basse, et relance l'écran de Tiron :
    # l'écoute continue, mais la page revient à l'accueil.
    time.sleep(8)
    toucher("Écouter")
    attendre("Batterie ménagée", "Revenir à l'écoute", delai=60)
    if any("Revenir à l'écoute" in t for t, _, _ in ecran()):
        toucher("Revenir à l'écoute")
    attendre("Batterie ménagée", delai=60)
    capturer("6-batterie-basse")
    toucher("Terminer")
    attendre("Réécouter", delai=60)
    retour()
    adb("shell", "dumpsys", "battery", "set", "level", "80")
    toucher("Réglages")
    toucher("Écrire plus tard")
    capturer("6-reglage-plus-tard")
    toucher("Retour à la liste")
    toucher("Écouter")
    attendre("J'enregistre")
    adb("shell", "input", "keyevent", "SLEEP")
    r = subprocess.run([sys.executable, "outils/parler-au-simulateur.py", str(sons / "phrase.wav")], capture_output=True, timeout=90)
    assert not r.returncode, f"la phrase n'est pas partie : {r.stderr.decode(errors='replace')[-1500:]}"
    time.sleep(2)
    adb("shell", "input", "keyevent", "WAKEUP")
    adb("shell", "wm", "dismiss-keyguard")
    time.sleep(2)
    toucher("Terminer")
    attendre("Écrire maintenant", delai=60)
    absent("frique")
    capturer("6-a-ecrire")
    dire("« Écrire plus tard » : débranché, Tiron garde le son sans l'écrire")
    adb("shell", "dumpsys", "battery", "set", "ac", "1")
    if "pcm_readi failed" in adb("logcat", "-d"):
        attendre("Rien n'a été entendu", delai=120)
    else:
        attendre("frique du Sud", "frique du sud", delai=120)
    attendre("Réécouter", delai=60)
    capturer("6-ecrit-branche")
    dire("Branché, il l'écrit de lui-même")
    toucher("Retour à la liste")
    toucher("Réglages")
    toucher("Écrire plus tard")
    toucher("Retour à la liste")
    adb("shell", "dumpsys", "battery", "reset")


def message_vocal(comment):
    comment()
    attendre("frique du Sud", "frique du sud", delai=120)
    attendre("Réécouter", delai=60)
    toucher("Réécouter")
    time.sleep(3)
    attendre("Arrêter la lecture", "00:0")
    capturer(f"7-vocal-{comment.__name__}")
    toucher("Retour à la liste")
    attendre("Écouter")


def par_le_selecteur():
    toucher("Écrire un fichier audio ou vidéo")
    time.sleep(3)
    for _ in range(5):
        textes = [t for t, _, _ in ecran()]
        if any("vocal.ogg" in t for t in textes):
            return toucher("vocal.ogg")
        if "Show roots" in textes:
            toucher("Show roots")
            toucher("Downloads")
        time.sleep(2)
    toucher("vocal.ogg", delai=5)


def par_un_partage():
    """Comme depuis WhatsApp : dans l'appli Fichiers d'Android, « Partager », puis Tiron."""
    fichiers = next(p for p in ("com.google.android.documentsui", "com.android.documentsui") if p in adb("shell", "pm", "list", "packages"))
    adb("shell", "am", "start", "-W", "-a", "android.intent.action.VIEW", "-t", "vnd.android.document/root",
        "-d", "content://com.android.providers.downloads.documents/root/downloads", "-p", fichiers)
    x, y = attendre("vocal.ogg")
    adb("shell", "input", "swipe", str(x), str(y), str(x), str(y), "1200")
    time.sleep(1)
    toucher("Share")
    for _ in range(3):
        if any(t == "Tiron" for t, _, _ in ecran()):
            break
        adb("shell", "input", "swipe", "500", "1900", "500", "700", "300")
        time.sleep(1)
    capturer("8-menu-de-partage")
    toucher("Tiron")


def venue_du_pc():
    # Changer la taille du texte recrée l'écran. L'ancienne page, restée en vie, prenait pour elle ce qui arrive ensuite.
    for taille in ("1.15", "1.0"):
        adb("shell", "settings", "put", "system", "font_scale", taille)
        time.sleep(6)
    attendre("Écouter")
    ouvrir_la_transcription_du_pc()
    attendre("Fête du quartier")
    capturer("9-venue-du-pc")
    dire("Une transcription venue du PC s'ouvre")
    toucher("Partager")
    attendre("Un document Word")
    retour()
    absent("Un document Word")
    attendre("Fête du quartier")
    dire("Le bouton retour ferme la feuille, pas l'écran")
    toucher("Partager")
    toucher("Vers Tiron sur le PC")
    ailleurs()
    time.sleep(2)
    capturer("10-partager")
    retour()
    lancer()
    dire("Le partage vers le PC propose le fichier à Android")


def mise_a_jour():
    """La version publiée, une transcription dedans, puis celle-ci par-dessus."""
    adb("install", "-r", precedente)
    lancer()
    attendre("Une seule chose avant de commencer", delai=90)
    ouvrir_la_transcription_du_pc()
    attendre("Fête du quartier", delai=60)
    adb("install", "-r", apk)
    lancer()
    attendre("Fête du quartier", delai=90)
    capturer("0-mise-a-jour")
    dire("Posée par-dessus la version publiée, l'appli retrouve ses transcriptions")
    adb("uninstall", APPLI)


def version():
    trouvee = re.search(r"versionName=(\S+)", adb("shell", "dumpsys", "package", APPLI))
    return trouvee and trouvee[1]


def toute_seule():
    """L'appli dépassée trouve la version publiée et s'installe sans que personne ne la regarde ni ne confirme."""
    def reveiller(numero):
        # Le système attend parfois encore que l'appli quitte l'écran.
        for _ in range(20):
            rendu = adb("shell", "cmd", "jobscheduler", "run", "-f", APPLI, str(numero), refus=True)
            if "Running job" in rendu:
                break
            time.sleep(2)
        else:
            raise AssertionError(f"Android ne réveille pas Tiron : {rendu}")
        fin = time.time() + 240
        while version() == "1.0.0":
            assert time.time() < fin, "la nouvelle version ne s'est pas installée"
            time.sleep(2)
        journal = adb("logcat", "-d", "-s", "Tiron:I")
        assert "PendingUserAction" not in journal, f"Android a demandé une confirmation : {journal[-600:]}"

    adb("uninstall", APPLI)
    adb("install", ancienne)
    assert version() == "1.0.0", version()
    adb("logcat", "-c")
    lancer()
    attendre("coche « Autoriser cette source »", delai=90)
    capturer("13-version-disponible")
    toucher("est disponible")
    toucher("Allow from this source", "Autoriser cette source")
    capturer("14-autorisation")
    # Android ferme parfois l'appli à qui il donne ce droit.
    retour()
    if APPLI not in adb("shell", "dumpsys", "activity", "activities").split("topResumedActivity", 1)[-1][:200]:
        lancer()
    attendre("est prêt", delai=240)
    capturer("15-version-prete")
    adb("shell", "input", "keyevent", "KEYCODE_HOME")
    time.sleep(3)
    reveiller(2)
    dire(f"Quittée, l'appli passe seule de la 1.0.0 à la {version()}, sans rien demander")

    # Une fois par jour, même si personne ne l'ouvre : Tiron n'est plus en mémoire et n'a rien téléchargé.
    # Android demande une confirmation à qui s'est déjà remplacé il y a moins de trente secondes.
    time.sleep(35)
    adb("uninstall", APPLI)
    adb("install", ancienne)
    adb("shell", "appops", "set", APPLI, "REQUEST_INSTALL_PACKAGES", "allow")
    adb("logcat", "-c")
    lancer()
    attendre("Une seule chose avant de commencer", delai=90)
    adb("shell", "input", "keyevent", "KEYCODE_HOME")
    time.sleep(3)
    adb("shell", "am", "kill", APPLI)
    reveiller(1)
    lancer()
    try:
        attendre("Une seule chose avant de commencer", delai=20)
    except AssertionError:
        # Android n'ouvre pas une appli qu'il finit de remplacer, et ne réessaie pas.
        if "currently frozen" not in adb("logcat", "-d"):
            raise
        lancer()
        attendre("Une seule chose avant de commencer", delai=90)
    dire(f"Réveillée par Android sans avoir été ouverte, elle passe à la {version()}")


def ouvrir_la_transcription_du_pc():
    adb("shell", "am", "start", "-W", "-a", "android.intent.action.VIEW", "-d", media("recue.tiron"), "-t", "application/octet-stream",
        "--grant-read-uri-permission", "-n", activite())


def arret_brutal():
    adb("shell", "am", "force-stop", APPLI)
    lancer()
    toucher("Écouter", delai=60)
    attendre("J'écoute", delai=60)
    time.sleep(8)
    adb("shell", "am", "force-stop", APPLI)
    lancer()
    attendre("Discussion du", delai=60)
    toucher("Discussion du")
    attendre("Réécouter", delai=30)
    dire("Arrêtée net pendant une écoute, l'appli garde l'enregistrement")
    retour()


def raccourci():
    assert "Écouter" in adb("shell", "dumpsys", "shortcut"), "le raccourci de l'icône manque"
    adb("shell", "am", "force-stop", APPLI)
    refus = adb("shell", "am", "start", "-n", f"{APPLI}/.Raccourci", refus=True)
    assert "Permission Denial" in refus or "not exported" in refus, f"une autre appli pourrait ouvrir le micro : {refus}"
    adb("root")
    adb("wait-for-device")
    time.sleep(3)
    adb("shell", "am", "start", "-n", f"{APPLI}/.Raccourci")
    attendre("J'écoute", delai=90)
    # Les boutons de la notification.
    adb("shell", "am", "startservice", "-n", f"{APPLI}/.Veille", "-a", "pause")
    attendre("Reprendre")
    adb("shell", "am", "startservice", "-n", f"{APPLI}/.Veille", "-a", "terminer")
    attendre("Réécouter", delai=60)
    son = adb("shell", f"find /data/data/{APPLI}/files/transcriptions -name 'enregistrement.*'").splitlines()
    assert son and all(f.endswith(".m4a") for f in son), f"le son n'est pas compressé : {son}"
    dire("Le raccourci écoute, seulement depuis l'écran d'accueil ; la notification commande ; le son est compressé")


def sombre():
    adb("shell", "cmd", "uimode", "night", "yes")
    adb("shell", "am", "force-stop", APPLI)
    lancer()
    attendre("Écouter", delai=60)
    capturer("11-accueil-sombre")
    toucher("Réglages")
    attendre("Mots à corriger")
    capturer("12-reglages-sombre")
    adb("shell", "cmd", "uimode", "night", "no")


try:
    for f in ("vocal.ogg", "recue.tiron"):
        # Juste après l'allumage, Android 16 n'ouvre pas encore son stockage.
        for essai in range(40):
            try:
                adb("push", str(sons / f), f"/sdcard/Download/{f}")
                break
            except RuntimeError:
                if essai == 39:
                    raise
                time.sleep(3)
    adb("shell", "content", "call", "--method", "scan_volume", "--uri", "content://media", "--arg", "external_primary")
    if precedente:
        mise_a_jour()
    premiere_fois()
    ecouter()
    batterie()
    message_vocal(par_le_selecteur)
    dire("Un message vocal choisi dans les fichiers s'écrit")
    message_vocal(par_un_partage)
    dire("Un message vocal partagé depuis une autre appli s'écrit")
    venue_du_pc()
    arret_brutal()
    raccourci()
    sombre()
    pannes = adb("logcat", "-d", "-s", "AndroidRuntime:E")
    assert APPLI not in pannes, pannes
    if ancienne:
        toute_seule()
        pannes = adb("logcat", "-d", "-s", "AndroidRuntime:E")
        assert APPLI not in pannes, pannes
    dire("Tout va bien")
except BaseException:
    capturer("erreur")
    raise
finally:
    (captures / "journal.txt").write_bytes(adb("logcat", "-d", binaire=True))
    (captures / "arrets.txt").write_text(adb("shell", "dumpsys", "activity", "exit-info", APPLI), encoding="utf-8")
