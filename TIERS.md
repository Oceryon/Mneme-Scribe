# Ce que Tiron doit à d'autres

## Modèles, téléchargés au premier lancement

| Rôle | Modèle | Auteurs | Licence |
|---|---|---|---|
| Parole vers texte | [Parakeet Ultra](https://huggingface.co/moondream/parakeet-ultra), dérivé de [Parakeet TDT 0.6B v3](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3), converti pour sherpa-onnx | Moondream, NVIDIA | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/deed.fr) |
| Distinguer les voix | ResNet34-LM de [WeSpeaker](https://github.com/wenet-e2e/wespeaker) | Équipe WeSpeaker | CC BY 4.0 |
| Repérer les silences | [Silero VAD](https://github.com/snakers4/silero-vad) | Silero Team | MIT |

Ils sont redistribués sans modification, sous d'autres noms de fichiers.

## Logiciels, compris dans l'installateur ou l'appli Android

| Logiciel | Auteurs | Licence |
|---|---|---|
| [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) | Xiaomi Corporation et contributeurs | [Apache 2.0](https://www.apache.org/licenses/LICENSE-2.0) |
| [ONNX Runtime](https://github.com/microsoft/onnxruntime) | Microsoft Corporation | MIT |
| [NAudio](https://github.com/naudio/NAudio) | Mark Heath et contributeurs | MIT |
| [Ical.Net](https://github.com/ical-org/ical.net) | Rian Stockbower et contributeurs | MIT |
| [Noda Time](https://nodatime.org) | The Noda Time Authors | Apache 2.0 |
| [Velopack](https://github.com/velopack/velopack) | Velopack Ltd. et contributeurs | MIT |
| [.NET MAUI](https://github.com/dotnet/maui) et [ASP.NET Core](https://github.com/dotnet/aspnetcore), sur Android | .NET Foundation et contributeurs | MIT |
| [AndroidX](https://developer.android.com/jetpack/androidx), sur Android | The Android Open Source Project | Apache 2.0 |
| [.NET](https://github.com/dotnet/runtime) et [WPF](https://github.com/dotnet/wpf) | .NET Foundation et contributeurs | MIT |

## Essais et mesures

Les deux phrases de `tests/Tiron.Tests/extraits` et les mesures de `docs/mesures.md` viennent de [FLEURS](https://huggingface.co/datasets/google/fleurs) (Google, CC BY 4.0). Les mesures sur les voix viennent de [Multilingual LibriSpeech](https://www.openslr.org/94/) (CC BY 4.0).

## Texte de la licence MIT

Il vaut pour chaque logiciel et modèle marqué MIT ci-dessus, avec le nom de ses auteurs.

> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
