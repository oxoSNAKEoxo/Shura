# Comprendre la programmation en Python (débutant)

## 1. Qu'est-ce que Python ?
Python est un langage de programmation **interprété**, **multi-paradigme** et très lisible. Il est utilisé pour :
- le développement web (Django, Flask),
- la data science et l'IA (Pandas, NumPy, PyTorch),
- l'automatisation de tâches,
- la création de scripts et d'outils.

## 2. Les bases à connaître

### Variables et types de données
```python
nom = "Alice"        # chaîne de caractères (str)
age = 30             # entier (int)
prix = 19.99         # nombre flottant (float)
actif = True         # booléen (bool)
```

### Opérateurs et expressions
```python
x = 10 + 5   # 15
y = 10 / 3   # 3.333...
z = 10 % 3   # 1 (reste de la division)
```

### Structures de contrôle
```python
if age >= 18:
    print("Majeur")
else:
    print("Mineur")

for i in range(5):
    print(i)  # affiche 0, 1, 2, 3, 4
```

### Structures de données
```python
liste = [1, 2, 3]
dictionnaire = {"nom": "Alice", "age": 30}
ensemble = {1, 2, 3}
```

### Fonctions
```python
def saluer(nom):
    return f"Bonjour {nom}"

print(saluer("Alice"))  # Bonjour Alice
```

## 3. Bonnes pratiques pour un débutant
1. **Installez un environnement** : Python (python.org) + un éditeur comme VS Code.
2. **Écrivez petit à petit** : un script simple par jour.
3. **Lisez les erreurs** : les messages d'erreur Python sont très explicites.
4. **Utilisez les docstrings** : `help(fonction)` pour comprendre les fonctions intégrées.
5. **Exercez-vous** : sites comme HackerRank, Exercism ou le livre « Python Crash Course ».

## 4. Exemple complet
```python
def main():
    noms = ["Alice", "Bob", "Chloé"]
    for nom in noms:
        print(f"Bonjour {nom}")

if __name__ == "__main__":
    main()
```

## 5. Prochaines étapes
- Comprendre les listes de compréhension.
- Apprendre les modules et les packages (`import`, `pip install`).
- Créer un petit projet concret (script d'organisation de fichiers, petit jeu, etc.).
