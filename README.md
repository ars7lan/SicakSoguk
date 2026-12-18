# Sıcak Soğuk

.NET 10 tabanlı, gerçek zamanlı çok oyunculu konum tahmin oyunu. Oyuncular 7 seviyeli hiyerarşik harita ağacı üzerinde gizli hedefi bulmaya çalışır; sunucu her tahmin için en derin ortak ata (LCA) üzerinden sıcaklık ipucu (`Ice`, `Cool`, `Warm`, `Hot`, `VeryHot`, `Exact`) üretir.

## Mimari ve Teknoloji Yığını

- **Backend (`src/SicakSoguk.Api`):** ASP.NET Core Minimal API, SignalR, Entity Framework Core, PostgreSQL, Redis
- **Paylaşılan Domain (`src/SicakSoguk.Shared`):** Oyun sabitleri, zorluk seviyeleri, DTO'lar
- **İstemci (`src/SicakSoguk.Maui`):** .NET MAUI (XAML)
- **Testler (`tests/SicakSoguk.Tests`):** Harita şema doğrulama, LCA/bot motoru, cüzdan ve eşzamanlılık testleri
- **Harita Veri Aracı (`tools/map_pipeline`):** OpenStreetMap Overpass API'den yalnızca Python standart kütüphanesiyle veri çekip harita ve dil paketi üreten araç

## Oyun Kuralları ve Zorluklar

- **Oyuncu sayısı:** 2–10
- **Tur süreleri:** 10 / 15 / 20 sn
- **Modlar:** `ClassicBluff`, `TimedRace`, `HardCoop`
- **Jokerler:** `Freeze`, `Exile`, `Misdirect`
- **Haritalar:**
  - `Easy` (6 tur), `Medium` (8 tur), `Hard` (10 tur, 7 derinlikli klasik harita)
  - `ExtraHard` (12 tur, 7 derinlikli **Samsun** paketi: `Atakum`, `İlkadım`, `Canik` -> Mahalle -> Cadde/Sokak -> Gerçek Bina/Mekan -> Bölüm -> Oda/Alan -> Gizli Nokta)

## Kurulum ve Çalıştırma

### 1. Veritabanı ve Redis

```bash
docker compose up -d
```

### 2. API Sunucusu

```bash
dotnet run --project src/SicakSoguk.Api --launch-profile http
```

- Sağlık kontrolü: `http://localhost:5170/health`
- Samsun harita paketi: `http://localhost:5170/api/maps/ExtraHard`

### 3. .NET MAUI İstemcisi (macOS / MacCatalyst)

```bash
dotnet build src/SicakSoguk.Maui/SicakSoguk.Maui.csproj -t:Run -f net10.0-maccatalyst
```

### 4. Testler

```bash
dotnet test tests/SicakSoguk.Tests/SicakSoguk.Tests.csproj
```

## Samsun Harita Paketini Yeniden Üretme

```bash
python3 tools/map_pipeline/fetch_osm.py
python3 tools/map_pipeline/build_map.py
```

Ham Overpass çıktıları (`tools/map_pipeline/raw/`) `.gitignore` içindedir.

## Veri Kaynağı ve Lisans

Samsun harita paketindeki ilçe, mahalle ve cadde/sokak verileri © OpenStreetMap contributors (ODbL lisansı) kaynağından türetilmiştir. Ticari marka, işletme, hassas kurum ve özel bina adları anonimleştirilmiş/filtrelenmiştir.
