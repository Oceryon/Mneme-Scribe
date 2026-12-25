"""Fait entendre un fichier son au micro d'un Android simulé, par la porte de commande du simulateur (option « -grpc 8554 »).

    python outils/parler-au-simulateur.py phrase.wav      16 bits, une voie

Demande « grpcio-tools ». Le contrat vient du simulateur installé : $ANDROID_HOME/emulator/lib/emulator_controller.proto.
"""
import os
import sys
import tempfile
import wave
from pathlib import Path

import grpc
from google.protobuf import empty_pb2  # noqa: F401  (le contrat s'en sert)
from grpc_tools import protoc
import grpc_tools

contrat = Path(os.environ["ANDROID_HOME"]) / "emulator/lib/emulator_controller.proto"
dossier = tempfile.mkdtemp()
commun = Path(grpc_tools.__file__).parent / "_proto"
if protoc.main(["", f"-I{contrat.parent}", f"-I{commun}", f"--python_out={dossier}", f"--grpc_python_out={dossier}", str(contrat)]):
    sys.exit("le contrat du simulateur ne se lit pas")
sys.path.insert(0, dossier)
import emulator_controller_pb2 as mots  # noqa: E402
import emulator_controller_pb2_grpc as portes  # noqa: E402


def jeton():
    """Certaines versions du simulateur demandent un mot de passe, écrit à côté du téléphone en marche."""
    for d in (os.environ.get("XDG_RUNTIME_DIR", ""), str(Path.home() / ".android"), str(Path.home() / ".android/avd"), f"/run/user/{os.getuid()}"):
        for f in Path(d or "/nulle-part").glob("**/running/pid_*.ini"):
            for ligne in f.read_text().splitlines():
                if ligne.startswith("grpc.token="):
                    return [("authorization", "Bearer " + ligne.split("=", 1)[1])]
    return []


with wave.open(sys.argv[1]) as w:
    assert w.getsampwidth() == 2 and w.getnchannels() == 1, "16 bits et une voie"
    cadence, son = w.getframerate(), w.readframes(w.getnframes())


def paquets():
    forme = mots.AudioFormat(samplingRate=cadence, channels=mots.AudioFormat.Mono, format=mots.AudioFormat.AUD_FMT_S16)
    pas = cadence * 2 // 10
    for i in range(0, len(son), pas):
        yield mots.AudioPacket(format=forme, audio=son[i:i + pas])


with grpc.insecure_channel("localhost:8554") as fil:
    portes.EmulatorControllerStub(fil).injectAudio(paquets(), timeout=60, metadata=jeton())
print("Phrase envoyée au micro")
