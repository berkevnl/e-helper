#!/usr/bin/env python3
"""Check the Avalonia layout against the retained upstream WPF source, not a mockup."""
from pathlib import Path
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parents[1]
properties = ("Width", "Height", "Margin", "Padding", "Grid.Row", "Grid.Column", "Grid.RowSpan", "Grid.ColumnSpan", "FontSize", "FontWeight", "HorizontalAlignment", "VerticalAlignment", "BorderThickness", "CornerRadius")
for name, source in (("MainWindow", "MainWindow"), ("SettingsWindow", "UI/SettingsWindow"), ("ExtrasWindow", "UI/ExtrasWindow"), ("ColorPickerWindow", "UI/ColorPickerWindow")):
    old = ET.parse(root.parent / f"src/EHelper/{source}.xaml").getroot()[-1]
    new = ET.parse(root / f"src/EHelper.Avalonia/{name}.axaml").getroot()[-1]
    def nodes(element):
        # WPF-only triggers/effects are replaced by Avalonia styling, not layout elements.
        if element.tag.split('}')[-1] in ("ControlTemplate.Triggers", "Ellipse.Effect"):
            return
        yield element
        for child in element:
            yield from nodes(child)
    before, after = list(nodes(old)), list(nodes(new))
    assert len(before) == len(after), (name, "element count changed", len(before), len(after))
    for index, (a, b) in enumerate(zip(before, after)):
        tag = a.tag.split('}')[-1]
        assert tag == b.tag.split('}')[-1], (name, index, "element changed")
        for prop in properties:
            assert a.get(prop) == b.get(prop), (name, index, tag, prop, a.get(prop), b.get(prop))
    print(f"PASS: {name}: {len(before)} upstream layout elements and their dimensions retained")
