import type { CodeLanguage } from "./types";

export const formulaExample = String.raw`\int_0^1 x^2\,dx = \frac{1}{3}`;

export const mermaidExample = "flowchart LR\n    A[Гипотеза] --> B[Эксперимент]\n    B --> C[Вывод]";

export const codeExamples: Record<CodeLanguage, string> = {
  python: `def bubble_sort(values):
    for end in range(len(values) - 1, 0, -1):
        for i in range(end):
            if values[i] > values[i + 1]:
                values[i], values[i + 1] = values[i + 1], values[i]

def main():
    print("Hello World")
    values = [4, 3, 2, 5, 1]
    bubble_sort(values)
    print(values)

if __name__ == "__main__":
    main()`,
  javascript: `function bubbleSort(values) {
    for (let end = values.length - 1; end > 0; end--) {
        for (let i = 0; i < end; i++) {
            if (values[i] > values[i + 1]) {
                [values[i], values[i + 1]] = [values[i + 1], values[i]];
            }
        }
    }
}

function main() {
    console.log("Hello World");
    const values = [4, 3, 2, 5, 1];
    bubbleSort(values);
    console.log(values);
}

main();`,
  typescript: `function bubbleSort(values: number[]): void {
    for (let end = values.length - 1; end > 0; end--) {
        for (let i = 0; i < end; i++) {
            if (values[i] > values[i + 1]) {
                [values[i], values[i + 1]] = [values[i + 1], values[i]];
            }
        }
    }
}

function main(): void {
    console.log("Hello World");
    const values: number[] = [4, 3, 2, 5, 1];
    bubbleSort(values);
    console.log(values);
}

main();`,
  java: `import java.util.Arrays;

class Main {
    static void bubbleSort(int[] values) {
        for (int end = values.length - 1; end > 0; end--) {
            for (int i = 0; i < end; i++) {
                if (values[i] > values[i + 1]) {
                    int temp = values[i];
                    values[i] = values[i + 1];
                    values[i + 1] = temp;
                }
            }
        }
    }

    public static void main(String[] args) {
        System.out.println("Hello World");
        int[] values = {4, 3, 2, 5, 1};
        bubbleSort(values);
        System.out.println(Arrays.toString(values));
    }
}`,
  c: String.raw`#include <stdio.h>

void bubble_sort(int values[], int count) {
    for (int end = count - 1; end > 0; end--) {
        for (int i = 0; i < end; i++) {
            if (values[i] > values[i + 1]) {
                int temp = values[i];
                values[i] = values[i + 1];
                values[i + 1] = temp;
            }
        }
    }
}

int main(void) {
    puts("Hello World");
    int values[] = {4, 3, 2, 5, 1};
    int count = sizeof(values) / sizeof(values[0]);
    bubble_sort(values, count);
    for (int i = 0; i < count; i++) {
        printf("%s%d", i ? ", " : "", values[i]);
    }
    putchar('\n');
    return 0;
}`,
  cpp: String.raw`#include <iostream>
#include <utility>
#include <vector>

void bubbleSort(std::vector<int>& values) {
    for (auto end = values.size(); end > 1; --end) {
        for (decltype(end) i = 1; i < end; ++i) {
            if (values[i - 1] > values[i]) {
                std::swap(values[i - 1], values[i]);
            }
        }
    }
}

int main() {
    std::cout << "Hello World\n";
    std::vector<int> values{4, 3, 2, 5, 1};
    bubbleSort(values);
    const char* separator = "";
    for (int value : values) {
        std::cout << separator << value;
        separator = ", ";
    }
    std::cout << '\n';
}`,
  csharp: `using System;

class Program
{
    static void BubbleSort(int[] values)
    {
        for (int end = values.Length - 1; end > 0; end--)
        {
            for (int i = 0; i < end; i++)
            {
                if (values[i] > values[i + 1])
                {
                    int temp = values[i];
                    values[i] = values[i + 1];
                    values[i + 1] = temp;
                }
            }
        }
    }

    static void Main()
    {
        Console.WriteLine("Hello World");
        int[] values = { 4, 3, 2, 5, 1 };
        BubbleSort(values);
        Console.WriteLine(string.Join(", ", values));
    }
}`,
  fsharp: `let bubbleSort (values: int array) =
    for last = values.Length - 1 downto 1 do
        for i = 0 to last - 1 do
            if values.[i] > values.[i + 1] then
                let temp = values.[i]
                values.[i] <- values.[i + 1]
                values.[i + 1] <- temp

let values = [| 4; 3; 2; 5; 1 |]
bubbleSort values
printfn "%A" values`,
  haskell: `bubblePass :: Ord a => [a] -> [a]
bubblePass (x:y:xs) = min x y : bubblePass (max x y : xs)
bubblePass xs = xs

bubbleSort :: Ord a => [a] -> [a]
bubbleSort xs = iterate bubblePass xs !! length xs

main :: IO ()
main = print (bubbleSort [4, 3, 2, 5, 1])`,
  sql: `-- SQLite
CREATE TEMP TABLE scores (name TEXT NOT NULL, points INTEGER NOT NULL);
INSERT INTO scores (name, points) VALUES ('Ada', 4), ('Grace', 1), ('Edsger', 3);
SELECT name, points FROM scores ORDER BY points ASC;`,
  json: `{
    "question": {
        "topic": "Sorting",
        "values": [4, 3, 2, 5, 1]
    },
    "result": [1, 2, 3, 4, 5]
}`
};
