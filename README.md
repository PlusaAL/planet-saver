# Planet Saver

Mars'ta hayatta kalma, üretim ve dünyalaştırma oyunu. Oyuncu Mars'a inen bir astronot olarak madenleri toplar, eşya ve makine üretir, araştırma yapar ve kızıl gezegeni adım adım yeşil, yaşanabilir bir dünyaya dönüştürür. Tek başına ya da en fazla 4 kişilik çevrimiçi ortak oyunla oynanabilir.

**Oyun Tasarım Belgesi (GDD):** [Docs/Planet_Saver_GDD.pdf](Docs/Planet_Saver_GDD.pdf)

## Özellikler

- Oksijen, açlık, susuzluk ve dayanıklılık ile hayatta kalma
- 10 maden türü, sandıklar, 25 bölmeli envanter, bozulan yiyecekler
- Teknoloji rehberi, üretim istasyonları ve 7 dallı, 37 düğümlü araştırma ağacı
- Oksijen, ısı, basınç, su, bitki ve biyokütle değerleriyle dünyalaştırma
- 9 bölge, kademeli yeşillenme, üç aşamada büyüyen ağaçlar, arılar ve kelebekler
- Gün/gece döngüsü, yağmur, keşif sisli bölge haritası
- 12 adımlı görev zinciri ve 17 başarım
- Davet koduyla katılınan 4 kişilik çevrimiçi ortak oyun
- 6 dil (Türkçe, İngilizce, İspanyolca, Fransızca, Portekizce, Rusça)

## Projeyi açmak

1. Unity Hub ile **Unity 6000.5.10f1** sürümünü kurun (Windows veya Mac Build Support modülleriyle).
2. Bu depoyu indirin ve Unity Hub'da **Add > Add project from disk** ile klasörü ekleyin.
3. İlk açılışta Unity paketleri ve varlıkları içe aktarır (birkaç dakika sürebilir).
4. `Assets/Scenes/MainMenu.unity` sahnesini açıp Play'e basın. Oyun sahnesi `Assets/Scenes/SampleScene.unity`'dir.

Derleme için Unity menüsünde **Tools > Build > Build Game** kullanılır.

## Teknik bilgiler

- Unity 6 (6000.5.10f1), Universal Render Pipeline 17.5, C#
- Netcode for GameObjects ve Unity Multiplayer Services (Relay) ile çevrimiçi oyun
- Oyun kodu: `Assets/Scripts`, editör araçları: `Assets/Editor`, shader'lar: `Assets/Shaders`
