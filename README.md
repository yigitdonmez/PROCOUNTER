# ProCounter 🍏🤖

AI-powered, cross-platform calorie and macro-nutrient tracker built with .NET MAUI and ASP.NET Core.

> 🇬🇧 [English](#-english) &nbsp;|&nbsp; 🇹🇷 [Türkçe](#-türkçe)

---

## 📱 Screenshots

<p align="center">
  <img src="docs/screenshots/main.png" width="19%" alt="Main screen with the daily goal, wave and goal ring">
  <img src="docs/screenshots/daily-goal.png" width="19%" alt="Daily goal panel">
  <img src="docs/screenshots/food-options.png" width="19%" alt="Options of a food">
  <img src="docs/screenshots/empty-day.png" width="19%" alt="A day without entries">
  <img src="docs/screenshots/main-tr.png" width="19%" alt="Main screen in Turkish">
</p>

---

## 🇬🇧 English

### 📖 About The Project
**ProCounter** is a cross-platform, AI-powered calorie and macro-nutrient tracking mobile application. It replaces the traditional food-logging flow — searching for foods and entering portion sizes by hand — with natural language input. A user simply types what they ate, and an LLM extracts precise nutritional data instantly.

### ✨ Key Features
- **🧠 AI-Powered Natural Language Processing** — Powered by the **Gemini API**, the app parses complex, natural-language food descriptions and calculates calories, protein, carbs, and fat automatically.
- **🌍 True Dynamic Localization** — Seamless English/Turkish support via custom XAML `ValueConverter`s and `AppResources`. The UI language switches instantly, with no app restart required.
- **🎨 Modern, Responsive UI/UX**
  - A daily goal for calories and macros, stored on the device. An animated wave rises behind the numbers and changes color as the day gets closer to the goal, around a ring of equalizer bars.
  - A week strip where every day fills up towards the goal, and foods grouped by meal.
  - Every option, question, and message slides up in one bottom sheet.
  - A clean, native-feeling interface achieved by overriding default platform behaviors (e.g., globally removing the native Android `Entry` underline via `EntryHandler` mapping).
- **☁️ Cloud-Native Architecture** — Backend deployed on **Render**, backed by a serverless **PostgreSQL** database hosted on **Neon**.
- **🔐 Secure Sessions** — JWT-based authentication for secure, private user data management.
- **📊 Advanced Data Management** — Full CRUD on meal entries: adjust portion weights (macros recalculate automatically), change meal type (breakfast, lunch, snack, etc.), and sort daily consumption by macro or calorie value.

### 🛠️ Technology Stack
| Layer | Technology |
|---|---|
| Frontend / Mobile | C#, .NET MAUI, XAML |
| Backend / API | ASP.NET Core Web API, Entity Framework Core |
| Database | PostgreSQL (Neon Serverless) |
| Deployment | Render |
| AI Integration | Gemini API |
| Architecture | RESTful API, XAML data binding (mobile) |

### 🌐 Try It Live
The `CalorieApi` HttpClient registered in `MauiProgram.cs` already points to the live, deployed backend on Render — no need to run your own API or database to try the app.
Just download the APK from the [latest release](https://github.com/yigitdonmez/PROCOUNTER/releases/latest) to your Android device, or follow the steps:

1. Clone the repository.
2. Open the solution and build/run the `CalorieTracker.Mobile` project on an emulator or device (see [Prerequisites](#prerequisites) below).
3. That's it — the app connects to the live API automatically.

> ⚠️ This is a free-tier deployment: the first request may take 30–60 seconds to wake the service up (cold start), and usage is subject to Gemini API rate limits.

### 🚀 Getting Started

#### Prerequisites
- [.NET 10.0 SDK](https://dotnet.microsoft.com/download)
- Visual Studio 2022, or VS Code with the MAUI extension
- Android emulator or physical device

#### Installation
1. Clone the repository:
   ```bash
   git clone https://github.com/yigitdonmez/ProCounter.git
   ```
2. Open the solution in your IDE.
3. Configure the backend's secrets with `dotnet user-secrets`. All three are required, and `appsettings.Development.json` is tracked by git, so never put them there:
   ```bash
   cd CalorieTracker.Api
   dotnet user-secrets set "Jwt:Key" "<random text, at least 32 characters>"
   dotnet user-secrets set "Gemini:ApiKey" "<your Gemini API key>"
   dotnet user-secrets set "ConnectionStrings:Default" "<your PostgreSQL connection string>"
   ```
   The mobile base address is already configured in `MauiProgram.cs` (`AddHttpClient("CalorieApi", ...)`) to point to the live deployment — only change it if you want to run the backend locally instead.
4. Create or update the database tables (repeat this whenever a new migration is added):
   ```bash
   dotnet tool install --global dotnet-ef
   dotnet ef database update
   ```
5. Run the API project.
6. Build and run the `CalorieTracker.Mobile` project.

> ⚠️ Never commit real API keys or connection strings to `appsettings.json`. Use user secrets or environment variables instead (on Render: `Jwt__Key`, `Gemini__ApiKey`, `ConnectionStrings__Default`).

---

## 🇹🇷 Türkçe

### 📖 Proje Hakkında
**ProCounter**, yapay zeka destekli, çapraz platform bir kalori ve makro besin takip mobil uygulamasıdır. Geleneksel manuel yemek arama ve porsiyon girme sürecini ortadan kaldırır. Kullanıcı yediğini doğal bir dille yazar, bir LLM bu metni işleyerek makro besin değerlerini anında ve hassas şekilde hesaplar.

### ✨ Öne Çıkan Özellikler
- **🧠 Yapay Zeka Destekli Doğal Dil İşleme** — **Gemini API** entegrasyonu sayesinde uygulama, karmaşık yemek tariflerini veya günlük konuşma dilindeki girdileri anlar; kalori, protein, karbonhidrat ve yağ değerlerini otomatik hesaplar.
- **🌍 Tam Dinamik Lokalizasyon** — XAML `ValueConverter` mimarisi ve `AppResources` kullanılarak İngilizce/Türkçe dil desteği eklenmiştir. Dil değişimi, uygulamayı yeniden başlatmadan anında gerçekleşir.
- **🎨 Modern ve Akıcı UI/UX**
  - Cihazda saklanan günlük kalori ve makro hedefi. Gün hedefe yaklaştıkça sayıların arkasında yükselen ve renk değiştiren bir dalga ile equalizer çubuklarından oluşan bir hedef halkası.
  - Her günün hedefe göre dolduğu hafta şeridi ve öğünlere göre gruplanmış yemek listesi.
  - Bütün seçenekler, sorular ve mesajlar tek bir alt panelde, aşağıdan kayarak açılır.
  - Android'in varsayılan alt çizgili `Entry` tasarımı gibi platforma özgü detaylar `EntryHandler` üzerinden ezilerek modern ve temiz bir arayüz elde edilmiştir.
- **☁️ Bulut Tabanlı Mimari** — Backend **Render** üzerinde barındırılır; veritabanı olarak **Neon** üzerinde çalışan sunucusuz **PostgreSQL** kullanılır.
- **🔐 Güvenli Oturum Yönetimi** — Kullanıcı verilerinin gizliliği için JWT tabanlı kimlik doğrulama uygulanmıştır.
- **📊 Gelişmiş Veri Yönetimi** — Öğünler üzerinde tam CRUD kontrolü: gramaj değiştirildiğinde makrolar otomatik yeniden hesaplanır, öğün tipi güncellenebilir, günlük tüketim listesi makro veya kaloriye göre sıralanabilir.

### 🛠️ Teknoloji Yığını
| Katman | Teknoloji |
|---|---|
| Önyüz / Mobil | C#, .NET MAUI, XAML |
| Arkayüz / API | ASP.NET Core Web API, Entity Framework Core |
| Veritabanı | PostgreSQL (Neon Serverless) |
| Dağıtım | Render |
| Yapay Zeka Entegrasyonu | Gemini API |
| Mimari | RESTful API, XAML veri bağlama (mobil) |

### 🌐 Canlı Olarak Deneyin
`MauiProgram.cs` içinde kayıtlı `CalorieApi` HttpClient'ı, Render üzerinde yayında olan gerçek backend'e zaten bağlı — uygulamayı denemek için kendi API'ni veya veritabanını çalıştırmana gerek yok.
Sadece [son sürümdeki](https://github.com/yigitdonmez/PROCOUNTER/releases/latest) APK dosyasını Android cihazınıza yükleyin ya da adımları izleyin:

1. Repository'yi klonla.
2. Solution'ı aç ve `CalorieTracker.Mobile` projesini bir emülatörde veya cihazda derleyip çalıştır (aşağıdaki [Gereksinimler](#gereksinimler) kısmına bak).
3. Bu kadar — uygulama canlı API'ye otomatik olarak bağlanır.

> ⚠️ Bu ücretsiz (free-tier) bir deployment: ilk istek servisi "uyandırmak" için 30–60 saniye sürebilir (cold start), ayrıca kullanım Gemini API rate limitlerine tabidir.

### 🚀 Kurulum ve Başlangıç

#### Gereksinimler
- [.NET 10.0 SDK](https://dotnet.microsoft.com/download)
- Visual Studio 2022 veya MAUI eklentili VS Code
- Android emülatörü veya fiziksel cihaz

#### Kurulum Adımları
1. Projeyi klonlayın:
   ```bash
   git clone https://github.com/yigitdonmez/ProCounter.git
   ```
2. Çözüm (solution) dosyasını IDE'nizde açın.
3. Backend'in gizli bilgilerini `dotnet user-secrets` ile tanımlayın. Üçü de zorunludur; `appsettings.Development.json` git tarafından takip edildiği için bu bilgileri oraya yazmayın:
   ```bash
   cd CalorieTracker.Api
   dotnet user-secrets set "Jwt:Key" "<en az 32 karakterlik rastgele metin>"
   dotnet user-secrets set "Gemini:ApiKey" "<Gemini API anahtarınız>"
   dotnet user-secrets set "ConnectionStrings:Default" "<PostgreSQL bağlantı cümleniz>"
   ```
   Mobil tarafta base address zaten `MauiProgram.cs` içinde (`AddHttpClient("CalorieApi", ...)`) canlı deployment'a bağlı olarak ayarlı — sadece backend'i lokal çalıştırmak istersen değiştir.
4. Veritabanı tablolarını oluşturun veya güncelleyin (yeni migration eklendiğinde tekrarlayın):
   ```bash
   dotnet tool install --global dotnet-ef
   dotnet ef database update
   ```
5. API projesini çalıştırın.
6. `CalorieTracker.Mobile` projesini derleyip çalıştırın.

> ⚠️ Gerçek API anahtarlarını veya bağlantı cümlelerini `appsettings.json` içine commit etmeyin. Bunun yerine user secrets veya ortam değişkenleri kullanın (Render'da: `Jwt__Key`, `Gemini__ApiKey`, `ConnectionStrings__Default`).

---

## 👤 Author
**Salih Yiğit Dönmez**
[GitHub](https://github.com/yigitdonmez) · [LinkedIn](https://www.linkedin.com/in/salih-yigit-donmez)

## 📄 License
**Copyright (c) 2026. All Rights Reserved.**
This project is proprietary and intended solely as a portfolio showcase. Unauthorized copying, modification, distribution, or use of this software, via any medium, is strictly prohibited.