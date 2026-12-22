//! Build native launcher resources offline, without a display or GPU.
mod commands;
use std::{env, fs, path::PathBuf};

// A shallow engraving in the empty center of the launcher. Channel offsets
// bend the reflection at the bamboo joints without sampling the user's desktop.
fn flute(x: f64, y: f64, channel: f64) -> f64 {
    let t = (x - 565.) * 0.66 + (930. - y) * 0.751;
    let mut u = (x - 565.) * 0.751 - (930. - y) * 0.66;
    if !(-56.0..=730.).contains(&t) || u.abs() > 64. {
        return 0.;
    }
    let fade = ((t + 56.) / 170.).min((730. - t) / 70.).min(1.);
    let node = (t + 38.).rem_euclid(147.);
    let joint = ((10. - (node - 8.).abs()) / 10.).max(0.);
    u += (channel - 1.) * (0.8 + joint * 2.0);
    let width = 32. + 7. * joint + (75. - t).max(0.) * 0.09;
    let side = u / width;
    if side.abs() > 1. || t > 709. - 15. * (1. - side * side) {
        return 0.;
    }
    let glint = (1. - (side + 0.5).abs() * 4.).max(0.);
    let hole = [157., 241., 332., 455.]
        .iter()
        .any(|s| (t - s) * (t - s) + u * u < 95.);
    let ink = if hole {
        17.
    } else if (357.0..386.0).contains(&t) || t > 686. {
        11. + 2. * (t * 1.65).sin()
    } else {
        3. + 8. * side.abs().powi(6) + 9. * joint - 6. * glint + (u * 0.9 + t * 0.012).sin()
    };
    fade * ink
}

fn lens(width: usize, height: usize, radius: usize, dark: bool) -> Vec<u8> {
    let mut pixels = Vec::with_capacity(width * height * 4);
    let (w, h, r) = (width as f64, height as f64, radius as f64);
    let depth = 22_f64.min(r * 0.49);
    let base = if dark {
        [39., 36., 36.]
    } else {
        [247., 247., 245.]
    };
    for row in 0..height {
        for col in 0..width {
            let (x, y) = (col as f64, row as f64);
            let gradient = 4. * (1. - x / w - y / h);
            let dx = x + 0.5 - (x + 0.5).clamp(r, w - r);
            let dy = y + 0.5 - (y + 0.5).clamp(r, h - r);
            let d = (dx * dx + dy * dy).sqrt().max(0.001);
            let z = (r - d).max(0.);
            if z >= depth {
                for (channel, tone) in base.iter().enumerate() {
                    let etching = if width == 1440 {
                        let flute = flute(x, y, channel as f64);
                        let dist = (x - 777.).hypot(y - 665.);
                        let sun = ((204. - dist + flute * 0.4) / 3.).clamp(0., 1.);
                        let tint = if dark { [0., 2., 11.] } else { [10., 8., 1.] };
                        flute + sun * tint[channel]
                    } else {
                        0.
                    };
                    pixels.push((tone + gradient + if dark { etching } else { -etching }) as u8);
                }
                pixels.push(230);
                continue;
            }
            let (nx, ny) = (dx / d, dy / d);
            let slope = 1. - z / depth;
            let glint = (nx * 0.55 + ny * 0.83).powi(4);
            let rim = (-z * 0.66).exp() * (0.24 + 0.76 * glint);
            // Snell's law at three refractive indices, sampling a local light field in BGRA order.
            for (channel, index) in [1.54, 1.51, 1.48].iter().enumerate() {
                let shift = 34. * (slope.asin() - (slope / index).asin()).tan();
                let (sx, sy) = (x - shift * nx, y - shift * ny);
                let c = channel as f64;
                let light = (sx * 0.009 + sy * 0.011 + c * 0.35).sin();
                let band = (sx * 0.017 - sy * 0.014 + 1.4 * light + c * 0.72).sin();
                let shine = rim * 158. + slope * (22. + band * 27. + light * 14.);
                pixels.push((base[channel] + gradient + if dark { shine } else { -shine }) as u8);
            }
            pixels.push((230. - 34. * slope) as u8);
        }
    }
    pixels
}

fn main() -> std::io::Result<()> {
    let out = PathBuf::from(env::args_os().nth(1).expect("output directory"));
    fs::write(out.join("commands.txt"), commands::command_table())?;
    fs::write(out.join("guided.txt"), commands::guided())?;
    for (name, w, h, r) in [
        ("Panel", 1440, 1088, 46),
        ("Dialog", 820, 412, 32),
        ("Pill", 956, 148, 74),
        ("Note", 400, 120, 24),
    ] {
        for (theme, dark) in [("Day", false), ("Night", true)] {
            let rgba = lens(w, h, r, dark);
            assert_eq!(rgba.len(), w * h * 4);
            assert_eq!(rgba[4 * (w * (h / 2) + w / 2) + 3], 230);
            assert!(rgba[4 * (w / 2) + 3] < 210);
            let mut data = Vec::with_capacity(8 + rgba.len());
            data.extend((w as u32).to_le_bytes());
            data.extend((h as u32).to_le_bytes());
            data.extend(rgba);
            fs::write(out.join(format!("{name}{theme}.bgra")), data)?;
        }
    }
    Ok(())
}
