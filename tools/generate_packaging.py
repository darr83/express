#!/usr/bin/env python3
"""Designs the packaging: a printed label for every product, from its made-up brand and what is inside.

Run from the repository root, after tools/generate_products.py:   python3 tools/generate_packaging.py

Writes godot/Assets/Packaging:
  labels.webp      one 256 x 256 cell per product; the top three quarters are the main panel, the rest a strip
                   for the front edge or top of the pack
  pictures.webp    a small picture of every main panel in its real proportions, in the same order, for menus
  packaging.json   for each product: its cell, pack shape and the colours of its pack, cap and contents

Needs Pillow and these open fonts (Debian/Ubuntu packages): fonts-inter fonts-lobster fonts-lobstertwo
fonts-bebas-neue fonts-comfortaa fonts-urw-base35 fonts-dancingscript fonts-yanone-kaffeesatz fonts-cabin
fonts-roboto-slab fonts-noto-color-emoji. Only pictures made with them go in the game, not the fonts.
"""
import functools
import glob
import json
import math
import os
import re
import sys
from multiprocessing import Pool

from PIL import Image, ImageDraw, ImageFont

OUT = os.path.join("godot", "Assets", "Packaging")
CELL, MAIN = 256, 192
PICTURE = 64
F = "/usr/share/fonts/"
FONTS = {
    "inter": F + "opentype/inter/Inter-Bold.otf", "black": F + "opentype/inter/Inter-Black.otf", "lobster": F + "opentype/lobster/lobster.otf",
    "two": F + "opentype/lobstertwo/LobsterTwo-BoldItalic.otf", "bebas": F + "opentype/bebas-neue/BebasNeue-Bold.otf",
    "round": F + "truetype/comfortaa/Comfortaa-Bold.ttf", "serif": F + "opentype/urw-base35/P052-Bold.otf",
    "century": F + "opentype/urw-base35/C059-Bold.otf", "bookman": F + "opentype/urw-base35/URWBookman-DemiItalic.otf",
    "script": F + "opentype/dancingscript/DancingScript-Bold.otf", "kaffee": F + "opentype/yanone-kaffeesatz/YanoneKaffeesatz-Bold.otf",
    "cabin": F + "opentype/cabin/Cabin-Bold.otf", "slab": F + "opentype/roboto/slab/RobotoSlab-Bold.otf",
    "emoji": F + "truetype/noto/NotoColorEmoji.ttf",
}

# Brand: lettering, badge shape, badge colour, lettering colour, background pattern, accent
BRANDS = {
    "Fizzco": ("lobster", "swoosh", "#12305f", "#ffffff", "bubbles", "#ffb400"),
    "Zestling": ("round", "pill", "#ffffff", "#e8590c", "rays", "#ffe066"),
    "Kestrel Springs": ("serif", "plain", "#0b4f7a", "#ffffff", "waves", "#8fd3f4"),
    "Harrowgate Brewery": ("century", "shield", "#1d2b20", "#f0d58a", "plain", "#c79a3a"),
    "Vineyard Row": ("bookman", "plain", "#f5efe0", "#4a1f2a", "plain", "#a88a4a"),
    "Old Tannery": ("slab", "ribbon", "#3a2417", "#f3dfb4", "plain", "#b98336"),
    "Larder & Vale": ("bookman", "pill", "#fff8e7", "#5b2c12", "check", "#e0a030"),
    "Casa Tavola": ("two", "ribbon", "#b3261e", "#ffffff", "stripes", "#2f7d32"),
    "Morning Mill": ("slab", "sun", "#ffc93c", "#5a2d0c", "rays", "#ffffff"),
    "Little Acorn": ("round", "cloud", "#ffffff", "#3b7ea1", "dots", "#ffd6a5"),
    "Snugglebug": ("lobster", "pill", "#7b5ea7", "#ffffff", "dots", "#ffcfe1"),
    "Crumbleby's": ("bookman", "pill", "#c21f30", "#ffffff", "rays", "#ffd166"),
    "Mill Road Bakery": ("slab", "ribbon", "#5b3a1e", "#fff1d6", "stripes", "#e4a853"),
    "Trattoria Verde": ("two", "plain", "#1e5631", "#ffffff", "check", "#d64533"),
    "Kitchen Table": ("century", "pill", "#27364a", "#ffffff", "check", "#e7b75f"),
    "Harbour & Thread": ("cabin", "ribbon", "#1f3247", "#ffffff", "stripes", "#c8b28a"),
    "Voltline": ("bebas", "bolt", "#15181d", "#ffe100", "rays", "#ffe100"),
    "Cocoa Yard": ("lobster", "swoosh", "#4b1e0f", "#ffe3b0", "swirl", "#e6a23c"),
    "Sherbet & Sons": ("round", "pill", "#ffffff", "#d6246e", "stripes", "#ffe25a"),
    "Pemberton's": ("century", "ribbon", "#3d1450", "#f6d77e", "swirl", "#f6d77e"),
    "Crunchwell": ("black", "burst", "#ffd400", "#b3131b", "rays", "#ffffff"),
    "Saltmarsh": ("slab", "ribbon", "#22404d", "#ffffff", "waves", "#d9c7a0"),
    "Spudsworth": ("lobster", "swoosh", "#7a1f12", "#ffe9b8", "rays", "#ffcf4a"),
    "Cloverdown Dairy": ("bookman", "pill", "#ffffff", "#1f6b3b", "hills", "#8fd18a"),
    "Moorcombe": ("two", "swoosh", "#17479e", "#ffffff", "hills", "#bfe3ff"),
    "Lunchbox & Co": ("kaffee", "pill", "#ffb703", "#2b2d42", "check", "#ffffff"),
    "Deli Street": ("bebas", "ribbon", "#22252b", "#ffffff", "stripes", "#e63946"),
    "Harbour & Quay": ("serif", "plain", "#123d5a", "#ffffff", "waves", "#9fd8e8"),
    "Greenacre Farms": ("slab", "sun", "#2f6b2a", "#ffffff", "hills", "#ffd35c"),
    "Butcher's Row": ("century", "ribbon", "#7c1420", "#ffffff", "stripes", "#f0d9b5"),
    "Frostfield": ("black", "swoosh", "#0c5fae", "#ffffff", "snow", "#c9efff"),
    "Polar Kitchen": ("kaffee", "pill", "#ffffff", "#0b3c78", "snow", "#7fd0ff"),
    "Harbour Hale": ("slab", "ribbon", "#c8102e", "#ffffff", "waves", "#ffd447"),
    "Orchard Lane": ("two", "pill", "#ffffff", "#2e7d32", "hills", "#ffcf56"),
    "Sparkleworks": ("black", "burst", "#ffe135", "#1546a0", "bubbles", "#ffffff"),
    "Homefold": ("cabin", "pill", "#ffffff", "#2d5b88", "dots", "#bcd9f2"),
    "Brightwash": ("black", "swoosh", "#ff6b00", "#ffffff", "bubbles", "#ffe135"),
    "Clearmere": ("round", "plain", "#ffffff", "#1c5d7a", "waves", "#bfe8ee"),
    "Sterling & Sage": ("serif", "plain", "#33443a", "#f2ead2", "plain", "#b7a26a"),
    "Pearlgrin": ("round", "swoosh", "#d81e3f", "#ffffff", "waves", "#8fe0ff"),
    "Waggington's": ("lobster", "bone", "#ffffff", "#8a3b12", "dots", "#ffc94d"),
    "Whiskerfield": ("two", "pill", "#4a2a6a", "#ffffff", "dots", "#ffb3c7"),
    "Tinsmith's": ("slab", "ribbon", "#1d3557", "#ffffff", "stripes", "#f1c453"),
    "Playmoor": ("round", "burst", "#ff3d5a", "#ffffff", "dots", "#ffe14d"),
    "Festive Lane": ("lobster", "ribbon", "#b01226", "#ffffff", "snow", "#ffd86b"),
}

# What is inside, first match wins: words in the product's name, pictures for the pack, pack colour, colour of the contents.
GOODS = [
    # Drinks
    (r"Diet Cola", "🧊", "#c9ced6", "#2a0f08"), (r"Cola", "🥤", "#a81420", "#2a0f08"), (r"Lemonade", "🍋", "#f4cf1f", "#f3f1c4"),
    (r"Orangeade|Sports Drink Orange|Orange Squash", "🍊", "#f57c13", "#ff8a1c"), (r"Sparkling Tropical", "🍍🥭", "#f0a01e", "#ffb12e"),
    (r"Energy Drink", "⚡", "#15181d", "#c8d63a"), (r"Tonic", "🫧", "#2f8f9d", "#e4f4f6"), (r"Ginger Ale", "🫚", "#b9812c", "#e0a94c"),
    (r"Iced Tea", "🍑", "#ef9a5b", "#b5561a"), (r"Strawberry Flavoured Water", "🍓", "#ee6f8e", "#ffe0e6"),
    (r"Sparkling Spring", "🏔️", "#2b7f5f", "#dff3ee"), (r"Mineral Water|Spring Water", "🏔️", "#3f9bd8", "#dff1fb"),
    (r"Apple Juice", "🍏", "#7cb342", "#d9b23a"),
    # Alcohol
    (r"Lager", "🍺", "#1f5a34", "#d9a520"), (r"Golden Ale", "🍺", "#c4821e", "#5a2c0a"), (r"Cider", "🍎", "#a8291f", "#7a3b0c"), (r"Stout", "🍺", "#1a1614", "#1a0d08"),
    (r"Merlot", "🍇", "#5c1028", "#24060c"), (r"Sauvignon", "🍇", "#d8d9a0", "#7d8f3a"), (r"^Rosé|Rosé$", "🌸", "#efb1b0", "#e58c86"),
    (r"Prosecco", "🥂", "#cbb06a", "#3f5a2a"), (r"Champagne", "🍾", "#c9a24a", "#22331d"),
    (r"Whisky", "🥃", "#7a4415", "#b8651b"), (r"Gin and Tonic", "🍋‍🟩", "#3d8f86", "#e8f5f0"), (r"Gin", "🌿", "#2d6f7d", "#d3ecef"), (r"Vodka", "❄️", "#5a87b8", "#e6f0f6"),
    # Ready meals and food to go come before their ingredients
    (r"Pizza", "🍕", "#b3261e", "#d98a3a"), (r"Lasagne|Bolognese", "🍝", "#a62b1f", "#b23a20"), (r"Macaroni", "🧀", "#e0a21c", "#f0c14b"), (r"Hoops$|Penne|Spaghetti", "🍝", "#1f5fa8", "#ecc65a"),
    (r"Tikka|Curry", "🍛", "#c4571a", "#c8641f"), (r"Sweet and Sour", "🥡", "#bf2f1f", "#d9632a"), (r"Cottage Pie", "🥘", "#5c3a26", "#c98d45"),
    (r"Steak and Ale", "🥧", "#6a3a1f", "#c58a43"), (r"Quiche", "🥧", "#d8a13a", "#e5b85a"), (r"Stir Fry", "🥦🥕", "#3f7f3a", "#7fae4a"),
    (r"Coleslaw", "🥬", "#8cb85a", "#eee9cf"), (r"Garlic", "🧄🥖", "#4c8f3f", "#d9b36a"),
    (r"Egg and Cress", "🥚", "#7aa63a", "#f3df8a"), (r"Tuna and Sweetcorn", "🐟🌽", "#2b7fa8", "#e8d8a8"), (r"Ham", "🥪", "#d3617a", "#e8b0a8"),
    (r"Chicken Salad S", "🥪", "#d98f1f", "#e8d2a0"), (r"Sandwich", "🥪", "#c98a1f", "#e8d2a0"), (r"Caesar", "🌯", "#5f8f3a", "#e0c48a"), (r"Meatball", "🥖", "#a33a1f", "#c99350"),
    (r"Pasta Pot", "🍅🌿", "#c23a26", "#e0a040"), (r"Chicken and Bacon", "🥗", "#4f8f3a", "#8fbf5a"), (r"Sushi", "🍣", "#1f2a33", "#f2ece2"), (r"Fruit Pot", "🍓🥝", "#e0496b", "#f08a4a"), (r"Snack Egg", "🥚", "#d9a02a", "#e2ad55"),
    # Fish
    (r"Smoked Salmon", "🐟", "#243b4f", "#f08a5f"), (r"Salmon Fillets", "🐟", "#1f6f8f", "#f5916a"), (r"Fish Cakes|Fingers", "🐟", "#1f63a8", "#dd9a3a"), (r"Battered", "🐟🍟", "#1f63a8", "#dda544"),
    (r"Sardines", "🐟", "#c9352b", "#c9ced6"), (r"Tuna Steaks", "🐟", "#1b5570", "#a83248"), (r"Tuna", "🐟", "#1668a8", "#d6b79c"), (r"Prawns", "🦐", "#e0664a", "#f7a184"), (r"Cod|Haddock|White Fish", "🐟", "#2a7fa3", "#f2eee6"),
    # Meat
    (r"Corned Beef", "🐄", "#8f1f1f", "#9c3a34"), (r"Meat-Free|Plant", "🌱", "#3f8f3a", "#8a4a35"), (r"Burgers", "🍔", "#b8391f", "#7a3b26"), (r"Beef|Steak$", "🥩", "#8f1c26", "#a8202e"),
    (r"Bacon", "🥓", "#a8323a", "#d9706a"), (r"Sausages", "🌭", "#a8482a", "#d99078"), (r"Pork", "🥩", "#c25a62", "#e8a49c"), (r"Lamb", "🐑", "#7a2438", "#b03a44"),
    (r"Nuggets$", "🍗", "#e08a1a", "#d9962f"), (r"Noodles", "🍜", "#e0781a", "#f0cf7a"), (r"Chicken Soup", "🍲", "#e0a21c", "#ecd28a"), (r"Chicken (Breast|and)|Whole Chicken", "🍗", "#d98a2a", "#f2c4b0"), (r"Turkey", "🦃", "#7a4a26", "#f0c4b4"), (r"Duck", "🦆", "#3f5a4a", "#b85a50"),
    # Dairy
    (r"Whole Milk", "🥛", "#1f5fbf", "#fbf9f2"), (r"Semi-Skimmed", "🥛", "#2f9a4a", "#fbf9f2"), (r"Skimmed", "🥛", "#d0303a", "#fbf9f2"), (r"Oat Drink", "🌾", "#c9a36a", "#efe3c8"),
    (r"Shortbread", "🍪", "#a81f2c", "#e8c27a"), (r"Croissants", "🥐", "#c98a2f", "#d99a45"), (r"Peanut Butter", "🥜", "#b9651f", "#b9772f"), (r"Butter$", "🧈", "#e8b81f", "#f7e08a"), (r"Sunflower", "🌻", "#f0b81a", "#f2cf3a"),
    (r"Carrot Puffs", "🥕", "#ef8a2a", "#f29a4e"), (r"Puffs", "🧀", "#ef7f1a", "#f29a2e"), (r"Red Leicester", "🧀", "#c9471f", "#ee8a2a"), (r"Cheddar", "🧀", "#1f3f73", "#f5cf6a"), (r"Soft Cheese|Cottage", "🐄", "#4f9fc4", "#fbf9f2"),
    (r"Strawberry Yog", "🍓", "#e65a7a", "#f7c0cb"), (r"Greek", "🏛️", "#2f6fb8", "#fbf9f2"), (r"Mousse", "🍫", "#5a2d1a", "#5a2d1a"), (r"Double Cream", "🍮", "#a8325a", "#fbf6e6"), (r"Eggs$", "🥚", "#8a7a5a", "#d9a679"),
    # Bakery
    (r"Easter Egg Hunt", "🐣", "#8fcf5a", "#f7d94a"), (r"Easter Egg", "🐰", "#7a3fa0", "#6b3a1e"), (r"Digestives|Digestive", "🍪", "#c9541f", "#c98f4a"), (r"Custard Creams", "🍪", "#e8b31a", "#e6c06a"), (r"Chip Cookies", "🍪", "#5a3a8a", "#b9803f"),
    (r"Crackers$", "🧀", "#c96a1f", "#e6c98a"), (r"Chocolate Rolls", "🍫", "#6a2f1a", "#4a2413"), (r"Sponge", "🍰", "#d9486a", "#f2d08a"), (r"Wholemeal", "🌾", "#8a4f1f", "#a8743f"), (r"Thick White", "🍞", "#1f5fa8", "#e8c084"), (r"Bread", "🍞", "#e07a1a", "#d9a35a"),
    (r"Bagels", "🥯", "#2a4a7f", "#cf9550"), (r"Rolls", "🍞", "#c98a3a", "#f0d5a0"), (r"Crumpets|Muffins", "🧇", "#b8481f", "#e2b878"), (r"Pains", "🥐🍫", "#7a4a1f", "#c98a3f"), (r"Waffles", "🧇", "#e0a11a", "#e2ab45"), (r"Apple Pie", "🍎🥧", "#a82a1f", "#d99f4f"),
    # Confectionery and snacks
    (r"Baubles", "🎄", "#1f6b3a", "#d0202e"), (r"Selection Box", "🎅", "#c21f2c", "#5a2a14"), (r"Coins", "🪙", "#d9a21a", "#f2c230"), (r"Dark Chocolate", "🍫", "#2f1a14", "#2f1a14"), (r"Ice Cream Sticks", "🍦🍫", "#6a3019", "#4f2614"), (r"Hoops|Chocolate|Caramel", "🍫", "#6b2f8a", "#5a2d1a"),
    (r"Fruit Chews|Fruit Drops", "🍬🍓", "#f0578a", "#f28a3a"), (r"Peppermint", "🍃", "#1f8a8a", "#ffffff"), (r"Spearmint", "🌿", "#2f9a4a", "#e6f5e6"), (r"Jelly", "🍬", "#f29a1a", "#e8453a"), (r"Liquorice", "🍬", "#2a2a33", "#e86aa0"),
    (r"Ready Salted", "🥔🧂", "#c9202c", "#f2c45a"), (r"Vinegar Crisps", "🥔", "#1f7fb8", "#f2c45a"), (r"Onion Crisps", "🧀🧅", "#2f8a3f", "#f2c45a"), (r"Variety", "🥔", "#e8731a", "#f2c45a"), (r"Tortilla", "🌽", "#e0a01a", "#efc04f"), (r"Popcorn", "🍿", "#d9304a", "#fbeec4"),
    (r"Cashews", "🥜", "#5a7f3a", "#e8c890"), (r"Peanuts", "🥜", "#1f4f8f", "#d9a55a"), (r"Pretzels", "🥨", "#8a4a1f", "#a8622a"), (r"Potato Snacks", "🥔", "#d03a1f", "#f0c86a"), (r"Rice Cakes", "🍘", "#8fb86a", "#f5ecd2"),
    # Store cupboard
    (r"Rice", "🍚", "#2f6f9f", "#f7f2e4"), (r"Olive", "🫒", "#5f7a2a", "#b8b02f"), (r"Malt Vinegar", "🌾", "#6a3a1a", "#5a2a10"), (r"Flour", "🌾", "#c9a86a", "#ffffff"), (r"Sugar", "🍚", "#3f8fcf", "#ffffff"), (r"Baking Powder", "🧁", "#d95a8a", "#ffffff"),
    (r"Pepper$", "🌶️", "#2a2a2a", "#2f2620"), (r"Mixed Herbs", "🌿", "#4f7f3a", "#6a7f3f"), (r"Brown Sauce", "🍖", "#5a2a18", "#4a1f10"), (r"Mayonnaise", "🥚", "#f2d64a", "#fbf3d2"), (r"Ketchup", "🍅", "#c8202a", "#b0141c"), (r"Pickled", "🧅", "#6a7a2a", "#d9c98a"),
    (r"Jam$", "🍓", "#c8203a", "#a80f22"), (r"Honey$", "🍯", "#eda51a", "#e89a14"), (r"Corn Flakes", "🌽", "#f0b01a", "#f0b44a"), (r"Wheat Biscuits", "🌾", "#d9701a", "#c98f4a"), (r"Oats", "🥣", "#8a5a3a", "#e8d4ae"), (r"Cereal Bars", "🍯🌾", "#d98f1a", "#c98f4a"),
    # Tins
    (r"Peas", "🫛", "#2f8a3a", "#5fae3a"), (r"Mixed Vegetables", "🥕🌽", "#2f8a4a", "#e89a3a"), (r"Sweetcorn", "🌽", "#e8b81a", "#f5cf3a"), (r"Chopped Tomatoes", "🍅", "#b81f1f", "#c42a1f"), (r"Kidney", "🫘", "#7a1f2a", "#6a1a20"), (r"Baked Beans", "🫘", "#1f8a8f", "#d9641f"),
    (r"Tomato Soup", "🍅🥣", "#d03a1f", "#e0552a"), (r"Peach", "🍑", "#f0952a", "#f7ae4a"), (r"Chickpeas", "🫘", "#b98a3a", "#e2bf7f"), (r"Chilli", "🌶️", "#a81f1a", "#8f2f1a"),
    # Fruit and vegetables: the contents show through, so their colours matter most
    (r"Gala", "🍎", "#a8202a", "#c4342c"), (r"Banana", "🍌", "#e8c01a", "#f5d02f"), (r"Easy Peelers", "🍊", "#ef7f14", "#f78a16"), (r"Grapes", "🍇", "#7a2448", "#6f1f3f"), (r"Blueberries", "🫐", "#2f3f8a", "#34407f"), (r"Strawberries", "🍓", "#c9202f", "#d41f2c"),
    (r"Pears", "🍐", "#7f9a2f", "#b5b84a"), (r"Melon", "🍈", "#9aa83a", "#d9c46a"), (r"Mango", "🥭", "#e07f1a", "#e08a2a"), (r"Baking Potatoes|Potatoes", "🥔", "#8a6238", "#c9a066"), (r"Oven Chips", "🍟", "#c9202c", "#f2c65a"), (r"Carrot", "🥕", "#ef7a14", "#f07a16"),
    (r"Brown Onions", "🧅", "#a8682a", "#c4853a"), (r"Salad Tomatoes", "🍅", "#c9251f", "#d92b1f"), (r"Peppers", "🫑", "#3f8a2a", "#d9362a"), (r"Lettuce", "🥬", "#5f9a2f", "#b5d67a"), (r"Broccoli", "🥦", "#2f7a34", "#2f7034"), (r"Cauliflower", "🥦", "#8fae5a", "#f5efda"), (r"Cucumber", "🥒", "#2f7a34", "#2a6a2c"),
    (r"Mushrooms", "🍄‍🟫", "#8a6f55", "#f0e6d6"), (r"Leaf Salad", "🥗", "#4f9a2f", "#6fae3a"), (r"Coriander", "🌿", "#3f8a34", "#4a9a3a"), (r"Vanilla Ice", "🍦", "#e8c86a", "#fbf0cf"), (r"Summer Fruits", "🍓🫐", "#a81f5a", "#a8204a"),
    # Household
    (r"Washing Powder", "👕", "#2f7fd9", "#ffffff"), (r"Laundry Liquid", "👕", "#6a4fc0", "#7a5fd0"), (r"Fabric Conditioner", "🌸", "#4fb0d9", "#8fd0ee"), (r"Laundry Capsules", "🫧", "#7a3fc0", "#8a5fe0"), (r"Washing Up", "🍽️", "#3fa83f", "#6fce4a"), (r"Dishwasher", "🍽️", "#1f4fb8", "#ffffff"),
    (r"Surface Spray", "🧽", "#e8c81a", "#f2ec9a"), (r"Bathroom", "🛁", "#2f9fcf", "#bfe8f5"), (r"Bleach", "🚽", "#1f4fa8", "#e8eef5"), (r"Sacks", "🗑️", "#2f3a33", "#20242a"), (r"Kitchen Towels", "🧻", "#e8752a", "#ffffff"), (r"Toilet Tissue", "🧻", "#5f9fd9", "#ffffff"), (r"Facial", "🤧", "#8f7fd0", "#ffffff"), (r"Air Freshener", "🌼", "#7fc4a8", "#ffffff"),
    # Personal care and baby
    (r"Shampoo", "🫧", "#2f8fb8", "#5fc0d9"), (r"Everyday Conditioner", "💧", "#b85a9a", "#e8a0cf"), (r"Shower Gel", "🌊", "#1f7fc0", "#3fa8e0"), (r"Hand Soap", "🧼", "#5fb8a0", "#ffffff"), (r"Hand Wash", "🧼", "#4fae7f", "#a8e8c4"), (r"Deodorant", "💨", "#2a4f8f", "#ffffff"), (r"Toothpaste", "🦷", "#1f6fd0", "#ffffff"),
    (r"Toothbrush", "🪥", "#2fa0c0", "#3f8fe0"), (r"Mouthwash", "🍃", "#1fa89a", "#3fd0c0"), (r"Shaving", "🪒", "#3a4a5a", "#ffffff"), (r"Moisturising", "🧴", "#d9a08a", "#ffffff"), (r"Hairspray", "💇", "#8a3f7a", "#ffffff"), (r"Towels$", "🌸", "#c04f9a", "#ffffff"), (r"Razors", "🪒", "#2f5f7f", "#3f7fc0"),
    (r"Nappies", "👶", "#4fae9a", "#ffffff"), (r"Wipes", "👶", "#6fb8d9", "#ffffff"), (r"Puree", "🍎🍐", "#8fbf3a", "#c4c45a"), (r"Vegetable Bake", "🥕🥦", "#e8973a", "#e09a4a"), (r"Infant Milk", "🍼", "#4f8fd0", "#fbf6e6"), (r"Baby Bath", "🛁", "#8fc8e8", "#d0ecf7"), (r"Sleepsuits", "🧸", "#a8d0c0", "#f2e2b8"), (r"Baby Bottle", "🍼", "#e89ab0", "#ffffff"),
    # Pets
    (r"Rope Dog", "🐶", "#2f8fb8", "#d9553a"), (r"Dog Dental", "🦴", "#2f9a7a", "#d9b27a"), (r"Dog", "🐶", "#c9541f", "#9a5a3a"), (r"Cat Litter", "🐈", "#5f7a8a", "#cfc8ba"), (r"Cat", "🐱", "#7a3f9a", "#9a5a3a"), (r"Rabbit", "🐰", "#6a9a3a", "#9a8a4a"), (r"Bird", "🐦", "#3f8a5a", "#c9a860"),
    # Toys, seasonal, clothing and home
    (r"Bricks", "🧱", "#e0301f", "#f0c01a"), (r"Bear", "🧸", "#8a5fc0", "#a86f3a"), (r"Board Game", "🎲", "#1f5fb8", "#ffffff"), (r"Football", "⚽", "#2f8a3a", "#f5f5f5"), (r"Pens", "🖊️", "#1f4f9f", "#1f3f8f"), (r"Notebook", "📓", "#3f3f4f", "#e8e2d0"), (r"Halloween", "🎃", "#3a1f4f", "#f0801a"), (r"Barbecue", "🔥", "#2a2a2a", "#9a9a9a"), (r"Compost", "🪴", "#4f7a2a", "#4a3320"),
    (r"T-Shirt", "👕", "#4a6a8a", "#2f4f74"), (r"Leggings", "👖", "#7a4a6a", "#2a2a33"), (r"Joggers", "👟", "#3f8f9f", "#7a8088"), (r"Socks", "🧦", "#5a6a7a", "#3a4a63"), (r"Briefs", "🩲", "#6a7f9f", "#e6e8ec"), (r"Polo", "🏫", "#2f5f8f", "#f2f4f6"), (r"Bath Towel", "🛁", "#3f8a94", "#7fb8b8"),
    (r"Frying Pan", "🍳", "#c9412a", "#2a2a2a"), (r"Mugs", "☕", "#b8762f", "#e8e2d6"), (r"Batteries", "🔋", "#1f2a33", "#d9902a"), (r"Cable", "🔌", "#3a4a5f", "#f2f2f2"), (r"Earphones", "🎧", "#2a2f3a", "#f2f2f2"), (r"Kettle", "🫖", "#5a6470", "#c9ced4"),
]

# Package type (tools/generate_products.py): the pack model it is drawn with. Anything else is a printed box.
SHAPES = {
    "bottle": "bottle_500 bottle_750 bottle_1000 bottle_1500 bottle_2000", "can": "can_330 can_500 can_250", "sixpack": "multibottle_6", "cans": "multican_6 multican_24 beer_pack_4 beer_pack_12",
    "wine": "wine beer_bottle oil", "spirits": "spirits", "bag": "sweet_bag sharing_bag multipack_bag crisps nut_bag pasta_bag rice_bag frozen_bag salad_bag pet_bag litter treats garden bin_bags",
    "pouch": "pouch flour_bag", "tube": "tube", "sandwich": "sandwich", "meal": "wrap ready_meal pie sushi butter cheese", "tub": "pot tub yoghurt cream ice_cream formula yoghurt_4", "tin": "tin_400 tin_200 tin_large pet_tin",
    "jar": "jar jar_small spice", "squeezy": "squeezy wash_up detergent_bottle", "biscuits": "biscuit", "loaf": "loaf", "buns": "bakery_pack", "carton": "milk_1l", "jug": "milk_2l milk_4pt", "eggs": "eggs_6 eggs_12",
    "tray": "meat_tray meat_large bacon fish_tray", "round": "loose", "log": "cucumber", "produce": "produce_bag", "punnet": "punnet", "herb": "herb", "spray": "spray", "rolls": "roll_pack", "aerosol": "aerosol", "pump": "toiletry",
    "card": "toothbrush stationery pet_toy electrical socks", "folded": "clothing textile baby_clothes",
}
SHAPE_OF = {package: shape for shape, packages in SHAPES.items() for package in packages.split()}
SHAPE_BY_ITEM = {"Bananas": "bananas", "Galia Melon": "round", "Iceberg Lettuce": "leafy", "Cauliflower": "leafy", "Broccoli": "broccoli", "Fresh Coriander": "herb"}

# How much of a pack its label covers: (share of the width, share of the height). Round packs show half their girth.
LABEL = {"bottle": (1.5, 0.38), "can": (1.57, 0.92), "tin": (1.5, 0.88), "jar": (1.57, 0.48), "tub": (1.4, 0.86), "wine": (1.57, 0.36), "spirits": (0.8, 0.42), "pump": (1.5, 0.58), "squeezy": (1.5, 0.52),
         "spray": (1.45, 0.40), "aerosol": (1.5, 0.72), "tube": (1.5, 0.93), "herb": (1.2, 0.5), "jug": (0.97, 0.34), "carton": (0.96, 0.78), "produce": (0.54, 0.42), "sixpack": (1, 0.56), "cans": (1, 0.84), "rolls": (1, 0.76)}
SLEEVED = {"tray", "punnet", "buns", "eggs", "folded"}      # a band across the middle of the top
GLASS = {"Merlot": "#1b2412", "Sauvignon Blanc": "#8f9f45", "Rosé": "#eaa09a", "Prosecco": "#2f4a22", "Champagne Brut": "#18240f", "Golden Ale": "#4a230c", "Apple Cider": "#3a5a22", "Olive Oil": "#8a8f22", "Sunflower Oil": "#efc52e"}


def rgb(h):
    return tuple(int(h[i:i + 2], 16) for i in (1, 3, 5))


def mix(a, b, t):
    return tuple(int(round(x + (y - x) * t)) for x, y in zip(a, b))


def light(c):
    return (0.299 * c[0] + 0.587 * c[1] + 0.114 * c[2]) / 255


def hexed(c):
    return "#%02x%02x%02x" % tuple(c)


@functools.lru_cache(None)
def font(name, size):
    return ImageFont.truetype(FONTS[name], size)


@functools.lru_cache(None)
def picture(symbol):
    f = ImageFont.truetype(FONTS["emoji"], 109)
    im = Image.new("RGBA", (200, 200), (0, 0, 0, 0))
    ImageDraw.Draw(im).text((20, 20), symbol, font=f, embedded_color=True)
    box = im.getbbox()
    if box is None or box[2] - box[0] > 150:
        raise LookupError(f"no single picture for {symbol!r}")
    return im.crop(box)


def symbols(text):
    """Splits a string into pictures, keeping joined sequences together."""
    out = []
    for ch in text:
        if out and (ch in "\ufe0f\u200d" or out[-1].endswith("\u200d")):
            out[-1] += ch
        else:
            out.append(ch)
    return out


def wrap(words, n):
    """Every way of breaking words into n lines."""
    if n == 1:
        yield [" ".join(words)]
        return
    for i in range(1, len(words) - n + 2):
        for rest in wrap(words[i:], n - 1):
            yield [" ".join(words[:i])] + rest


def put_text(draw, text, box, name, fill, lines=3, align="centre", stroke=0, stroke_fill=None, upper=False):
    """Sets text as large as fits in box = (x, y, w, h), over up to the given number of lines."""
    x, y, w, h = box
    if w < 4 or h < 4:
        return
    text = text.upper() if upper else text
    words = text.split()
    probe = font(name, 100)
    best = (0, [text])
    for n in range(1, min(lines, len(words)) + 1):
        for option in wrap(words, n):
            wide = max(probe.getlength(s) for s in option)
            size = min(w / wide * 100, h / (n * 1.02) / 0.98)
            if size > best[0]:
                best = (size, option)
    size, option = best
    size = max(5, int(size * (0.94 if stroke else 1)))
    f = font(name, size)
    step = size * 1.02
    top = y + (h - step * len(option)) / 2 + step / 2
    for i, line in enumerate(option):
        at = (x + w / 2, top + i * step) if align == "centre" else (x, top + i * step)
        draw.text(at, line, font=f, fill=fill, anchor="mm" if align == "centre" else "lm",
                  stroke_width=max(1, int(size * stroke)) if stroke else 0, stroke_fill=stroke_fill)


def put_pictures(im, art, box, shadow=True):
    x, y, w, h = box
    names = symbols(art)
    n = len(names)
    side = min(h, w / (1 + 0.72 * (n - 1)))
    if side < 6:
        return
    total = side * (1 + 0.72 * (n - 1))
    for i, s in enumerate(names):
        p = picture(s)
        k = side / max(p.size)
        p = p.resize((max(1, int(p.width * k)), max(1, int(p.height * k))), Image.LANCZOS)
        px = int(x + (w - total) / 2 + i * side * 0.72 + (side - p.width) / 2)
        py = int(y + (h - p.height) / 2)
        if shadow:
            dark = Image.new("RGBA", p.size, (0, 0, 0, 70))
            im.paste(dark, (px + int(side * 0.03), py + int(side * 0.05)), p)
        im.paste(p, (px, py), p)


def pattern(im, kind, base, accent, seed):
    """The brand's own background."""
    d = ImageDraw.Draw(im, "RGBA")
    w, h = im.size
    m = min(w, h)
    soft = accent + (58,)
    if kind == "rays":
        cx, cy = w / 2, h * 0.52
        for i in range(0, 24, 2):
            a, b = i * math.tau / 24, (i + 1) * math.tau / 24
            r = w + h
            d.polygon([(cx, cy), (cx + r * math.cos(a), cy + r * math.sin(a)), (cx + r * math.cos(b), cy + r * math.sin(b))], fill=soft)
    elif kind == "stripes":
        step = max(8, m // 7)
        for x in range(0, w, step * 2):
            d.rectangle((x, 0, x + step - 1, h), fill=accent + (38,))
    elif kind == "check":
        step = max(8, m // 9)
        for x in range(0, w, step):
            for y in range(int(h * 0.80), h, step):
                if (x // step + y // step) % 2 == 0:
                    d.rectangle((x, y, x + step - 1, y + step - 1), fill=accent + (120,))
    elif kind in ("dots", "bubbles", "snow"):
        for i in range(26):
            x, y = (i * 97 + seed * 31) % w, (i * 61 + seed * 17) % h
            r = m * (0.02 + 0.045 * ((i * 7) % 5) / 5)
            if kind == "bubbles":
                d.ellipse((x - r, y - r, x + r, y + r), outline=accent + (150,), width=max(1, int(m * 0.008)))
            elif kind == "snow":
                for a in range(3):
                    c, s = math.cos(a * math.pi / 3) * r, math.sin(a * math.pi / 3) * r
                    d.line((x - c, y - s, x + c, y + s), fill=accent + (170,), width=max(1, int(m * 0.012)))
            else:
                d.ellipse((x - r, y - r, x + r, y + r), fill=accent + (85,))
    elif kind == "waves":
        for k in range(3):
            y0 = h * (0.72 + 0.10 * k)
            d.polygon([(x, y0 + math.sin(x / w * 9 + k * 2) * h * 0.035) for x in range(0, w + 1, 4)] + [(w, h), (0, h)], fill=accent + (62,))
    elif kind == "hills":
        d.ellipse((-w * 0.35, h * 0.70, w * 0.75, h * 1.6), fill=(70, 140, 50, 150))
        d.ellipse((w * 0.30, h * 0.74, w * 1.45, h * 1.7), fill=(100, 165, 60, 170))
    elif kind == "swirl":
        for k in range(4):
            r = m * (0.55 + 0.22 * k)
            d.arc((w * 0.9 - r, h * 0.95 - r, w * 0.9 + r, h * 0.95 + r), 0, 360, fill=accent + (70,), width=max(2, int(m * 0.035)))


def badge(im, box, brand, look):
    """The brand name on its own badge."""
    lettering, shape, colour, ink, _, accent = look
    d = ImageDraw.Draw(im, "RGBA")
    x, y, w, h = box
    colour, ink, accent = rgb(colour), rgb(ink), rgb(accent)
    edge = max(1, int(h * 0.06))
    inner = (x + w * 0.10, y + h * 0.14, w * 0.80, h * 0.72)
    if shape == "swoosh":
        d.polygon([(x, y + h * 0.18), (x + w, y), (x + w, y + h * 0.84), (x, y + h)], fill=accent)
        d.polygon([(x, y + h * 0.10), (x + w, y - h * 0.06), (x + w, y + h * 0.74), (x, y + h * 0.90)], fill=colour)
        inner = (x + w * 0.08, y + h * 0.08, w * 0.84, h * 0.70)
    elif shape in ("pill", "cloud", "bone"):
        d.rounded_rectangle((x + w * 0.03, y + h * 0.04, x + w * 0.97, y + h * 0.96), h * 0.44, fill=colour, outline=ink, width=edge)
    elif shape == "ribbon":
        d.polygon([(x, y + h * 0.20), (x + w, y + h * 0.20), (x + w * 0.96, y + h * 0.60), (x + w, y + h), (x, y + h), (x + w * 0.04, y + h * 0.60)], fill=mix(colour, (0, 0, 0), 0.35))
        d.rectangle((x + w * 0.06, y, x + w * 0.94, y + h * 0.86), fill=colour)
        d.line((x + w * 0.08, y + h * 0.77, x + w * 0.92, y + h * 0.77), fill=accent, width=edge)
        inner = (x + w * 0.10, y + h * 0.05, w * 0.80, h * 0.70)
    elif shape in ("burst", "sun"):
        n = 28
        d.polygon([(x + w / 2 + w * 0.51 * (1.0 if i % 2 else 0.90) * math.cos(i * math.pi / n), y + h / 2 + h * 0.56 * (1.0 if i % 2 else 0.86) * math.sin(i * math.pi / n)) for i in range(2 * n)], fill=colour)
        inner = (x + w * 0.13, y + h * 0.16, w * 0.74, h * 0.68)
    elif shape == "shield":
        d.polygon([(x + w * 0.04, y), (x + w * 0.96, y), (x + w * 0.96, y + h * 0.72), (x + w * 0.5, y + h * 1.06), (x + w * 0.04, y + h * 0.72)], fill=colour, outline=accent, width=edge)
        inner = (x + w * 0.10, y + h * 0.08, w * 0.80, h * 0.68)
    elif shape == "bolt":
        d.polygon([(x + w * 0.06, y), (x + w, y), (x + w * 0.94, y + h), (x, y + h)], fill=colour, outline=accent, width=edge)
    else:
        d.rectangle((x, y, x + w, y + h), fill=colour)
        d.rectangle((x, y + h - edge, x + w, y + h), fill=accent)
        inner = (x + w * 0.06, y + h * 0.10, w * 0.88, h * 0.74)
    put_text(d, brand, inner, lettering, ink, 2)


def leaf(d, cx, cy, r, fill):
    """The Maple Lane mark: a simple maple leaf."""
    pts = [(0, -1), (0.18, -0.62), (0.45, -0.72), (0.38, -0.30), (0.78, -0.42), (0.68, -0.18), (0.95, 0.05), (0.50, 0.30), (0.56, 0.52), (0.06, 0.42), (0.06, 1.0)]
    d.polygon([(cx + px * r, cy + py * r) for px, py in pts] + [(cx - px * r, cy + py * r) for px, py in reversed(pts)], fill=fill)


def goods(item):
    for words, art, colour, inside in GOODS:
        if re.search(words, item):
            return art, rgb(colour), rgb(inside)
    raise LookupError(f"no packaging design for {item!r}: add it to GOODS")


def style(p, colour):
    """Background and ink of a product's label."""
    if p["tier"] == "budget": return (247, 247, 243), mix(colour, (0, 0, 0), 0.15 if light(colour) < 0.6 else 0.4)
    if p["tier"] == "premium": return mix(colour, (16, 17, 22), 0.84), (222, 188, 112)
    if p["tier"] == "standard": return mix(colour, (255, 255, 255), 0.06), (255, 255, 255) if light(colour) < 0.66 else (38, 34, 30)
    return colour, (255, 255, 255) if light(colour) < 0.66 else (38, 34, 30)


def panel(p, item, size, strip=False):
    """Draws one side of a pack at the right proportions."""
    art, colour, _ = goods(item)
    ground, ink = style(p, colour)
    aspect = max(0.28, min(6.0, size[0] / size[1]))
    area = 90000 if strip else 200000
    h = int(math.sqrt(area / aspect))
    w = int(h * aspect)
    im = Image.new("RGB", (w, h), ground)
    d = ImageDraw.Draw(im, "RGBA")
    tier, brand = p["tier"], p["brand"]
    wide = aspect > 1.55
    pad = min(w, h) * 0.05

    if tier == "budget":
        d.rectangle((0, h * 0.90, w, h), fill=ink)
        d.rectangle((0, 0, w, h * 0.03), fill=ink)
        if wide:
            put_text(d, brand, (pad, h * 0.08, w * 0.62, h * 0.24), "inter", ink, 1, "left")
            put_text(d, item, (pad, h * 0.34, w * 0.64, h * 0.52), "black", (35, 38, 42), 2, "left")
            put_pictures(im, art, (w * 0.70, h * 0.10, w * 0.27, h * 0.74), False)
        else:
            put_text(d, brand, (pad, h * 0.06, w - 2 * pad, h * 0.12), "inter", ink, 2)
            put_text(d, item, (pad, h * 0.20, w - 2 * pad, h * 0.30), "black", (35, 38, 42), 3)
            put_pictures(im, art, (pad, h * 0.53, w - 2 * pad, h * 0.34), False)
    elif tier == "premium":
        e = max(2, int(min(w, h) * 0.012))
        d.rectangle((pad * 0.7, pad * 0.7, w - pad * 0.7, h - pad * 0.7), outline=ink, width=e)
        cream = (244, 236, 218)
        if wide:
            put_text(d, brand, (pad * 2, h * 0.12, w * 0.60, h * 0.24), "serif", ink, 1, "left")
            put_text(d, item, (pad * 2, h * 0.38, w * 0.60, h * 0.48), "bookman", cream, 2, "left")
            put_pictures(im, art, (w * 0.70, h * 0.17, w * 0.24, h * 0.66))
        else:
            leaf(d, w / 2, h * 0.115, min(w, h) * 0.055, ink)
            put_text(d, brand, (pad * 2, h * 0.17, w - 4 * pad, h * 0.13), "serif", ink, 2)
            d.line((w * 0.25, h * 0.325, w * 0.75, h * 0.325), fill=ink, width=e)
            put_text(d, item, (pad * 2, h * 0.34, w - 4 * pad, h * 0.24), "bookman", cream, 3)
            put_pictures(im, art, (pad * 2, h * 0.60, w - 4 * pad, h * 0.31))
    elif tier == "standard":
        green = (24, 84, 56)
        if wide:
            d.rectangle((0, 0, w * 0.30, h), fill=green)
            leaf(d, w * 0.15, h * 0.28, min(w * 0.13, h * 0.2), (244, 190, 70))
            put_text(d, brand, (w * 0.02, h * 0.50, w * 0.26, h * 0.40), "bookman", (255, 255, 255), 2)
            put_text(d, item, (w * 0.33, h * 0.12, w * 0.40, h * 0.76), "cabin", ink, 3, "left")
            put_pictures(im, art, (w * 0.75, h * 0.10, w * 0.23, h * 0.80))
        else:
            d.rectangle((0, 0, w, h * 0.21), fill=green)
            d.rectangle((0, h * 0.21, w, h * 0.225), fill=(244, 190, 70))
            r = min(h * 0.075, w * 0.10)
            leaf(d, pad + r, h * 0.105, r, (244, 190, 70))
            put_text(d, brand, (pad * 1.6 + 2 * r, h * 0.02, w - 2.4 * pad - 2 * r, h * 0.17), "bookman", (255, 255, 255), 1)
            r = min(w * 0.42, h * 0.225)
            d.ellipse((w / 2 - r, h * 0.475 - r, w / 2 + r, h * 0.475 + r), fill=(255, 255, 255, 235))
            put_pictures(im, art, (w / 2 - r * 0.76, h * 0.475 - r * 0.76, r * 1.52, r * 1.52), False)
            put_text(d, item, (pad, h * 0.715, w - 2 * pad, h * 0.225), "cabin", ink, 3)
    else:
        look = BRANDS[brand]
        pattern(im, look[4], ground, rgb(look[5]), sum(map(ord, item)))
        d = ImageDraw.Draw(im, "RGBA")
        outline = mix(ground, (0, 0, 0), 0.55) if light(ink) > 0.5 else (255, 255, 255)
        if wide:
            badge(im, (w * 0.02, h * 0.10, w * 0.46, h * 0.46), brand, look)
            put_text(d, item, (w * 0.03, h * 0.62, w * 0.62, h * 0.32), "cabin", ink, 2, "left", 0.05, outline)
            put_pictures(im, art, (w * 0.66, h * 0.06, w * 0.32, h * 0.88))
        else:
            tall = h * 0.26 if aspect > 0.6 else h * 0.20
            badge(im, (w * 0.04, h * 0.045, w * 0.92, tall), brand, look)
            put_pictures(im, art, (pad, h * 0.08 + tall, w - 2 * pad, h * 0.66 - tall))
            put_text(d, item, (pad, h * 0.745, w - 2 * pad, h * 0.195), "cabin", ink, 3, "centre", 0.05, outline)
    if not strip and not wide:
        put_text(d, p["size"], (w * 0.70, h * 0.947, w * 0.28, h * 0.043), "inter", (255, 255, 255) if tier == "budget" else ink, 1)
    return im


def design(p):
    """Returns the product's cell and the facts the game needs to draw its pack."""
    item = p["name"][len(p["brand"]) + 1:]
    w, h, depth = p["dims"]
    _, colour, inside = goods(item)
    ground, ink = style(p, colour)
    shape = SHAPE_BY_ITEM.get(item) or SHAPE_OF.get(p["package"], "box")
    flat = shape in ("biscuits", "loaf", "meal") or (shape in ("box", "bag") and h < 0.62 * min(w, depth))
    if shape == "bag" and flat:
        shape = "box"
    turn = False
    if shape in SLEEVED:
        main, strip = (w * 0.48, depth), (w * 0.48, h * 0.6)
    elif flat:
        main, strip = (w, depth), (w, h)
    else:
        a, b = LABEL.get(shape, (1.0, 1.0))
        main, strip = (w * a, h * b), (w, depth)
    if (flat or shape in SLEEVED) and main[1] > 1.5 * main[0]:
        turn, main = True, (main[1], main[0])      # long packs are read along their length

    cell = Image.new("RGB", (CELL, CELL), ground)
    front = panel(p, item, main)
    if turn:
        front = front.rotate(90, expand=True)
    cell.paste(front.resize((CELL, MAIN), Image.LANCZOS), (0, 0))
    cell.paste(panel(p, item, strip, True).resize((CELL, CELL - MAIN), Image.LANCZOS), (0, MAIN))

    body, cap = ground, ink if p["tier"] in ("budget", "premium") else mix(colour, (0, 0, 0), 0.35)
    if p["tier"] == "branded": cap = rgb(BRANDS[p["brand"]][2])
    if light(cap) > 0.93: cap = rgb(BRANDS[p["brand"]][3]) if p["tier"] == "branded" else cap
    if shape in ("jug", "carton"): cap = colour
    if shape == "wine": body = rgb(GLASS.get(item, "#2f4a22"))
    if shape in ("squeezy", "pump", "spray"): body = inside if shape == "squeezy" else mix(inside, (255, 255, 255), 0.25)
    if shape == "eggs": body = (150, 142, 126)
    picture = Image.new("RGBA", (PICTURE, PICTURE), (0, 0, 0, 0))
    face = panel(p, item, main)
    face.thumbnail((PICTURE - 2, PICTURE - 2), Image.LANCZOS)
    picture.paste(face, ((PICTURE - face.width) // 2, (PICTURE - face.height) // 2))
    return cell, picture, {"cell": 0, "shape": shape, "body": hexed(body), "cap": hexed(cap), "contents": hexed(inside),
                  "flat": flat, "deep": not flat and depth > 0.62 * w}


def main():
    products = []
    for path in sorted(glob.glob(os.path.join("godot", "Data", "Products", "*.json"))):
        with open(path, encoding="utf-8") as f:
            products += json.load(f)["products"]
    missing = {p["brand"] for p in products if p["tier"] == "branded"} - set(BRANDS)
    if missing:
        raise SystemExit(f"no brand design for {sorted(missing)}")
    for p in products:      # fail early, with a clear message, on anything new that has no design yet
        for symbol in symbols(goods(p["name"][len(p["brand"]) + 1:])[0]):
            picture(symbol)
    with Pool() as pool:
        cells = pool.map(design, products, 8)
    columns = math.ceil(math.sqrt(len(cells)))
    rows = math.ceil(len(cells) / columns)
    sheet = Image.new("RGB", (columns * CELL, rows * CELL), (128, 128, 128))
    pictures = Image.new("RGBA", (columns * PICTURE, rows * PICTURE), (0, 0, 0, 0))
    table = {}
    for i, (p, (cell, small, facts)) in enumerate(zip(products, cells)):
        sheet.paste(cell, (i % columns * CELL, i // columns * CELL))
        pictures.paste(small, (i % columns * PICTURE, i // columns * PICTURE))
        facts["cell"] = i
        table[p["id"]] = facts
    os.makedirs(OUT, exist_ok=True)
    sheet.save(os.path.join(OUT, "labels.webp"), quality=90, method=4)
    pictures.save(os.path.join(OUT, "pictures.webp"), quality=90, method=4)
    with open(os.path.join(OUT, "packaging.json"), "w", encoding="utf-8") as f:
        f.write('{\n  "columns": %d,\n  "rows": %d,\n  "products": {\n' % (columns, rows))
        f.write(",\n".join(f"    {json.dumps(k)}: {json.dumps(v)}" for k, v in table.items()))
        f.write("\n  }\n}\n")
    print(f"{len(cells)} labels, {columns} x {rows} cells")


if __name__ == "__main__":
    main()
