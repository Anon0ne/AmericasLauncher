<h1 align="center">☕ <a href="https://buymeacoffee.com/americaslauncher"><b>BANA BİR KAHVE ISMARLA</b></a></h1>
<p align="center"><b>Americas Launcher'ı desteklemek ve geliştirmek için bana bir kahve ısmarlayabilirsiniz. Unutmayın, Launcher ücretsizdir ve her zaman ücretsiz kalacaktır!</b></p>

[English](../README.md) | **Türkçe** | [Русский](README.ru.md) | [中文](README.zh.md) | [Español](README.es.md) | [Italiano](README.it.md) | [Polski](README.pl.md) | [Português (BR)](README.pt-BR.md) | [हिन्दी](README.hi.md)

# Americas Launcher

Windows üzerinde Xbox Series X|S (GDK) uyumluluk katmanlarını otomatik olarak kuran, güncelleyen, derleyen ve başlatan modern bir Windows başlatıcısıdır — dahili canlı port ilerleme takibi içerir.

> Bu proje **yalnızca yasal olarak sahip olduğunuz**, kendi PC'nize çıkarılmış oyunlar içindir. Americas Launcher oyun, anahtar veya konsol SDK dosyalarını **içermez, indirmez veya dağıtmaz**.

![Americas Launcher - Home](../docs/images/home-view.png)

![Americas Launcher - Launch View](../docs/images/launch-view.png)

## Özellikler

- **Modern 720p Arayüz:** Özel pencere kontrollerine ve 8 seçilebilir runner kartına sahip koyu lacivert & patriot temalı arayüz.
- **Tek Tıkla Kurulum / Güncelleme:**
  - Eksik bağımlılıkları `winget` üzerinden otomatik kontrol edip kurar (Git, Visual Studio C++ Build Tools, Rust).
  - Her runner'ın kaynak reposunu `git` ile klonlar, günceller ve yerel olarak derler.
- **Entegre Konsol Çıktısı:** Runner çıktıları ve ön-başlatma shader/pipeline derleme logları doğrudan launcher içindeki log kutusuna akar.
- **Stop Game:** Başlat butonuna bastıktan sonra buton **Stop Game**'e dönüşür; pipeline derlemesi sırasında bile tıklayarak işlemi ve arka plandaki runner sürecini durdurabilirsiniz.
- **Runner Ayarları:** Her runner için ayrı **Pipeline**, **Xbox Series X/S** ve **Çözünürlük** (`540p`, `720p`, `1080p`, `2K`, `4K`) ayarları.
- **Canlı Port Durumu:** [Portwatch VI](https://portwatch-vi.xyz/) üzerinden canlı ilerleme takibi.
- **Custom Runner'lar:** **Settings > Custom Runners** ile kendi runner'ınızdan üçe kadar ekleyebilirsiniz (Custom Runner 1, 2 ve 3): bir GitHub repo adresini (`.git` olmadan) yapıştırın, launcher onu diğer runner'lar gibi klonlar, derler ve başlatır. Repo bir VIctory fork'u gibi derlenmelidir (`cargo build --release`, `target\release\victory.exe`). Launch sayfasında karttaki kalemle yeniden adlandırabilirsiniz.
- **Home:** launcher Home sayfasıyla açılır: **Quick Play** (runner'ı bir kez kurun, sonra Check Update, Build ve Play), Release Notes ve Planned / Future Updates listesi.
- **Nvidia - VIctory sayfası:** Launch altında kendi sayfası var: Install / Check for updates, Play with Framegen, DLSS ayarları, fare ve klavye, kendi log kutusu.
- **Save ve Mods (yalnızca Nvidia - VIctory):** oyunun kayıt klasörünü ve mods klasörünü (`%LOCALAPPDATA%\victory\mods`) gösterir ve açar.
- **Auto Update:** Settings'te açıksa yeni launcher sürümleri, hiçbir şeye tıklamadan açılışta kurulur.

## Desteklenen Runnerlar

| Runner | Taban | En İyi GPU | Repo |
|---|---|---|---|
| **XCL** | Bağımsız Xbox Series uyumluluk katmanı | Both | [xcl-dev/xcl](https://github.com/xcl-dev/xcl) |
| **Dexnom - VIctory Based** | VIctory fork | Both | [DexNom/VIctory](https://github.com/DexNom/VIctory) |
| **KLBF-LAB** | VIctory fork | AMD | [PastiiJay/klbf-lab](https://github.com/PastiiJay/klbf-lab) |
| **VIctory(Original)** | Orijinal VIctory uyumluluk katmanı | Unknown | [Marvisak/VIctory](https://github.com/Marvisak/VIctory) |
| **hyphenn - VIctory Based** | VIctory fork | Unknown | [fxceless/victory-fork](https://github.com/fxceless/victory-fork) |
| **Nvidia - VIctory Based** | VIctory fork (AvatarManz tabanlı) | Nvidia | [trustno1-coder/VIctory-NVIDIA](https://github.com/trustno1-coder/VIctory-NVIDIA) |
| **CGBJ - Victory Based** | VIctory fork | Nvidia | [DoubleGhosty/cool_fox](https://github.com/DoubleGhosty/cool_fox) |
| **Custom Runner 1 / 2 / 3** | Kendi reponuz (VIctory fork gibi derlenir) | Unknown | Settings > Custom Runners'a girdiğiniz URL |

_Custom Runner'lar sizin eklediğiniz üçüncü taraf projelerdir; çalıştırmadan önce kodlarını inceleyin._

## Kullanım

1. Sol menüden **Settings**'i açın ve **Game Folder** ile **Game Executable** (`Game.exe`) yollarını seçin.
2. **Launch** sekmesine gidin ve kullanmak istediğiniz runner kartına tıklayın.
3. Bağımlılıkları kurmak ve runner'ı derlemek için **Install / Update** butonuna tıklayın.
4. **Launch Game** butonuna tıklayın. *(İlk kez shader/pipeline derlemesi birkaç dakika sürebilir.)*

## Lisans

[GNU GPL v2](../LICENSE) (`GPL-2.0-only`).
